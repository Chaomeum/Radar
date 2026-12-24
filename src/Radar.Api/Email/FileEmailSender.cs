using System.Net.Mail;
using System.Text;
using Microsoft.Extensions.Options;

namespace Radar.Api.Email;

/// <summary>Development provider: writes each email as an <c>.eml</c> file in <c>Radar:Email:DropDirectory</c>, so the channel is tested without credentials.</summary>
public sealed partial class FileEmailSender(IOptions<EmailOptions> options, ILogger<FileEmailSender> logger) : IEmailSender
{
    /// <inheritdoc />
    public async Task<EmailSendResult> SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var settings = options.Value;
        try
        {
            Directory.CreateDirectory(settings.DropDirectory);
            var path = Path.Combine(settings.DropDirectory, $"{message.Id:N}.eml");
            await File.WriteAllTextAsync(path, Build(message, settings), new UTF8Encoding(false), cancellationToken);
            LogWritten(message.Id, path);
            return EmailSendResult.Sent();
        }
        catch (IOException exception)
        {
            LogFailed(message.Id, exception);
            return EmailSendResult.Retry("The email could not be written to the drop directory.");
        }
    }

    internal static string Build(EmailMessage message, EmailOptions settings)
    {
        var boundary = $"radar-{message.Id:N}";
        var from = new MailAddress(settings.FromAddress ?? "radar@localhost", settings.FromName, Encoding.UTF8);
        var builder = new StringBuilder();
        builder.Append("From: ").Append(from.ToString()).Append("\r\n");
        builder.Append("To: ").Append(message.To).Append("\r\n");
        builder.Append("Subject: =?utf-8?B?").Append(Convert.ToBase64String(Encoding.UTF8.GetBytes(message.Subject))).Append("?=\r\n");
        builder.Append("MIME-Version: 1.0\r\n");
        var attachment = message.Attachment;
        if (attachment is null)
        {
            builder.Append("Content-Type: multipart/alternative; boundary=\"").Append(boundary).Append("\"\r\n\r\n");
            AppendPart(builder, boundary, "text/plain", message.Text);
            AppendPart(builder, boundary, "text/html", message.Html);
            builder.Append("--").Append(boundary).Append("--\r\n");
            return builder.ToString();
        }

        var inner = $"{boundary}-alt";
        builder.Append("Content-Type: multipart/mixed; boundary=\"").Append(boundary).Append("\"\r\n\r\n");
        builder.Append("--").Append(boundary).Append("\r\n");
        builder.Append("Content-Type: multipart/alternative; boundary=\"").Append(inner).Append("\"\r\n\r\n");
        AppendPart(builder, inner, "text/plain", message.Text);
        AppendPart(builder, inner, "text/html", message.Html);
        builder.Append("--").Append(inner).Append("--\r\n");
        builder.Append("--").Append(boundary).Append("\r\n");
        builder.Append("Content-Type: ").Append(attachment.ContentType).Append("; name=\"").Append(attachment.FileName).Append("\"\r\n");
        builder.Append("Content-Disposition: attachment; filename=\"").Append(attachment.FileName).Append("\"\r\n");
        builder.Append("Content-Transfer-Encoding: base64\r\n\r\n");
        builder.Append(Convert.ToBase64String(attachment.Content, Base64FormattingOptions.InsertLineBreaks)).Append("\r\n");
        builder.Append("--").Append(boundary).Append("--\r\n");
        return builder.ToString();
    }

    private static void AppendPart(StringBuilder builder, string boundary, string contentType, string body)
    {
        builder.Append("--").Append(boundary).Append("\r\n");
        builder.Append("Content-Type: ").Append(contentType).Append("; charset=utf-8\r\n");
        builder.Append("Content-Transfer-Encoding: base64\r\n\r\n");
        builder.Append(Convert.ToBase64String(Encoding.UTF8.GetBytes(body), Base64FormattingOptions.InsertLineBreaks)).Append("\r\n");
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Email {DeliveryId} written to {Path}")]
    private partial void LogWritten(Guid deliveryId, string path);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Email {DeliveryId} could not be written")]
    private partial void LogFailed(Guid deliveryId, Exception exception);
}
