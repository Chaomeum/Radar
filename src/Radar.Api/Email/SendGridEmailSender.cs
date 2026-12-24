using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using Radar.Api.Notifications;

namespace Radar.Api.Email;

/// <summary>Sends through the SendGrid v3 HTTP API (<c>POST /v3/mail/send</c>) with a Bearer key from configuration; it adds no package.</summary>
public sealed partial class SendGridEmailSender(IHttpClientFactory httpClients, IOptions<EmailOptions> options, TimeProvider clock, ILogger<SendGridEmailSender> logger) : IEmailSender
{
    /// <summary>Name of the <see cref="HttpClient"/> of this sender.</summary>
    public const string HttpClientName = "radar-email";

    /// <inheritdoc />
    public async Task<EmailSendResult> SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var settings = options.Value;
        using var request = new HttpRequestMessage(HttpMethod.Post, settings.SendGridEndpoint)
        {
            Content = new StringContent(Payload(message, settings), Encoding.UTF8, "application/json"),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", settings.SendGridApiKey);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(settings.TimeoutSeconds, 1, 120)));
        try
        {
            using var response = await httpClients.CreateClient(HttpClientName).SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            if (response.IsSuccessStatusCode)
            {
                return EmailSendResult.Sent();
            }

            LogRejected(message.Id, (int)response.StatusCode);
            return Classify(response.StatusCode, WebhookRetryPolicy.ParseRetryAfter(response.Headers.RetryAfter, clock.GetUtcNow()));
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return EmailSendResult.Retry("The email provider did not respond in time.");
        }
        catch (HttpRequestException exception)
        {
            LogConnectionFailed(message.Id, exception);
            return EmailSendResult.Retry("Could not connect to the email provider.");
        }
    }

    internal static string Payload(EmailMessage message, EmailOptions settings) => JsonSerializer.Serialize(new
    {
        personalizations = new[] { new { to = new[] { new { email = message.To } } } },
        from = new { email = settings.FromAddress, name = settings.FromName },
        subject = message.Subject,
        content = new[]
        {
            new { type = "text/plain", value = message.Text },
            new { type = "text/html", value = message.Html },
        },
        custom_args = new { radar_delivery = message.Id.ToString() },
        tracking_settings = new
        {
            click_tracking = new { enable = false, enable_text = false },
            open_tracking = new { enable = false },
        },
        attachments = message.Attachment is { } file
            ? new[] { new { content = Convert.ToBase64String(file.Content), type = file.ContentType, filename = file.FileName, disposition = "attachment" } }
            : null,
    }, IgnoreNulls);

    private static readonly JsonSerializerOptions IgnoreNulls = new() { DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull };

    // A 4xx other than 429/408 means the request or the account is wrong (bad key, unverified sender): retrying cannot fix it.
    internal static EmailSendResult Classify(HttpStatusCode status, TimeSpan? retryAfter) => (int)status switch
    {
        401 or 403 => EmailSendResult.Abandon("SendGrid rejected the credentials or the sender (401/403): check the API key and the verified sender."),
        429 or 408 => EmailSendResult.Retry("SendGrid asked to slow down.", retryAfter),
        >= 400 and < 500 => EmailSendResult.Abandon($"SendGrid rejected the email ({(int)status})."),
        _ => EmailSendResult.Retry($"SendGrid failed ({(int)status}).", retryAfter),
    };

    [LoggerMessage(Level = LogLevel.Warning, Message = "SendGrid rejected email {DeliveryId} with status {Status}")]
    private partial void LogRejected(Guid deliveryId, int status);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not connect to SendGrid for email {DeliveryId}")]
    private partial void LogConnectionFailed(Guid deliveryId, Exception exception);
}
