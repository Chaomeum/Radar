using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Radar.Api.Infrastructure.Excel;
using Radar.Api.Infrastructure.Persistence;
using Radar.Api.Notifications;

namespace Radar.Api.Email;

/// <summary>
/// Sends the staged emails through the configured provider and retries each with backoff until it is accepted or the attempts run out.
/// Several instances can run: a claim moves <c>next_attempt_at</c> forward (a lease), so no two instances take the same email.
/// Delivery is at least once.
/// </summary>
public sealed partial class EmailDispatcher(
    IServiceScopeFactory scopes,
    IOptions<EmailOptions> options,
    TimeProvider clock,
    ILogger<EmailDispatcher> logger) : BackgroundService
{
    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var settings = options.Value;
        if (!settings.IsConfigured)
        {
            LogDisabled();
            return;
        }

        LogStarted(settings.Provider);
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(Math.Max(1, settings.PollIntervalSeconds)), clock);
        do
        {
            try
            {
                while (await DispatchBatchAsync(stoppingToken) == BatchSize)
                {
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                LogRoundFailed(exception);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private int BatchSize => Math.Clamp(options.Value.BatchSize, 1, 200);

    /// <summary>Claims the due emails and attempts each one.</summary>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>How many were claimed.</returns>
    internal async Task<int> DispatchBatchAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<RadarDbContext>();
        var sender = scope.ServiceProvider.GetRequiredService<IEmailSender>();
        var now = clock.GetUtcNow();
        var batchSize = BatchSize;
        var lease = now + TimeSpan.FromSeconds((Math.Clamp(options.Value.TimeoutSeconds, 1, 120) * batchSize) + 30);
        var claimed = await db.EmailDeliveries
            .FromSql($"""
                UPDATE TOP ({batchSize}) radar.email_deliveries WITH (UPDLOCK, READPAST, ROWLOCK)
                SET next_attempt_at = {lease}
                OUTPUT inserted.*
                WHERE status = N'Pending' AND next_attempt_at <= {now}
                """)
            .IgnoreQueryFilters()
            .AsNoTracking()
            .ToListAsync(cancellationToken);

        foreach (var delivery in claimed)
        {
            var result = await sender.SendAsync(new EmailMessage(delivery.Id, delivery.Recipient, delivery.Subject, delivery.TextBody, delivery.HtmlBody, Attachment(delivery)), cancellationToken);
            await RecordAsync(db, delivery, result, cancellationToken);
        }

        return claimed.Count;
    }

    private static EmailAttachment? Attachment(EmailDelivery delivery) =>
        delivery is { AttachmentName: { } name, AttachmentContent: { } content } ? new EmailAttachment(name, TabularWorkbook.ContentType, content) : null;

    private async Task RecordAsync(RadarDbContext db, EmailDelivery delivery, EmailSendResult result, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var attempts = delivery.Attempts + 1;
        var pending = db.EmailDeliveries.IgnoreQueryFilters().Where(candidate => candidate.Id == delivery.Id && candidate.Status == EmailStatus.Pending);
        if (result.Succeeded)
        {
            await pending.ExecuteUpdateAsync(
                set => set
                    .SetProperty(candidate => candidate.Status, EmailStatus.Sent)
                    .SetProperty(candidate => candidate.Attempts, attempts)
                    .SetProperty(candidate => candidate.LastError, (string?)null)
                    .SetProperty(candidate => candidate.SentAt, now)
                    .SetProperty(candidate => candidate.AttachmentContent, (byte[]?)null),
                cancellationToken);
            LogSent(delivery.Id, attempts);
            return;
        }

        var error = ColumnLengths.Cut(result.Error, ColumnLengths.LastError);
        var exhausted = result.Permanent || attempts >= Math.Max(1, options.Value.MaxAttempts);
        var next = exhausted ? now : now + WebhookRetryPolicy.NextDelay(attempts, result.RetryAfter, Random.Shared.NextDouble());
        await pending.ExecuteUpdateAsync(
            set => set
                .SetProperty(candidate => candidate.Status, exhausted ? EmailStatus.Failed : EmailStatus.Pending)
                .SetProperty(candidate => candidate.Attempts, attempts)
                .SetProperty(candidate => candidate.LastError, error)
                .SetProperty(candidate => candidate.NextAttemptAt, next),
            cancellationToken);
        if (exhausted)
        {
            LogFailed(delivery.Id, attempts, error);
        }
        else
        {
            LogRetrying(delivery.Id, attempts, next, error);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Email dispatcher started with provider {Provider}")]
    private partial void LogStarted(string provider);

    [LoggerMessage(Level = LogLevel.Information, Message = "The email channel is not configured (Radar:Email); no email is staged or sent")]
    private partial void LogDisabled();

    [LoggerMessage(Level = LogLevel.Information, Message = "Email {DeliveryId} sent at attempt {Attempts}")]
    private partial void LogSent(Guid deliveryId, int attempts);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Email {DeliveryId} failed at attempt {Attempts}; next attempt at {NextAttemptAt}: {Error}")]
    private partial void LogRetrying(Guid deliveryId, int attempts, DateTimeOffset nextAttemptAt, string? error);

    [LoggerMessage(Level = LogLevel.Error, Message = "Email {DeliveryId} abandoned after {Attempts} attempt(s): {Error}")]
    private partial void LogFailed(Guid deliveryId, int attempts, string? error);

    [LoggerMessage(Level = LogLevel.Error, Message = "The email round failed; it is retried in the next round")]
    private partial void LogRoundFailed(Exception exception);
}
