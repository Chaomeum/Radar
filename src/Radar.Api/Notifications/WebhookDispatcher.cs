using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Radar.Api.Infrastructure.Messaging;
using Radar.Api.Infrastructure.Persistence;

namespace Radar.Api.Notifications;

/// <summary>
/// Delivers the queued webhooks to the application that created each screening, signed with its secret, and retries
/// with backoff until it answers 2xx or the attempts run out. Delivery is at least once: the receiver discards duplicates
/// by <c>X-Radar-Delivery</c>.
/// </summary>
public sealed partial class WebhookDispatcher(
    IServiceScopeFactory scopes,
    IHttpClientFactory httpClients,
    IOptions<WebhookOptions> options,
    TimeProvider clock,
    ILogger<WebhookDispatcher> logger) : BackgroundService
{
    public const string HttpClientName = "radar-webhooks";

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var settings = options.Value;
        if (!settings.Enabled)
        {
            LogDisabled();
            return;
        }

        var batchSize = BatchSize;
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(Math.Max(1, settings.PollIntervalSeconds)), clock);
        LogStarted(settings.Secrets.Count);
        do
        {
            try
            {
                while (await DispatchBatchAsync(stoppingToken) == batchSize)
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

    private int MaxParallelReceivers => Math.Clamp(options.Value.MaxParallelReceivers, 1, 64);

    private TimeSpan Timeout => TimeSpan.FromSeconds(Math.Clamp(options.Value.TimeoutSeconds, 1, 120));

    /// <summary>Claims the due deliveries and attempts each one.</summary>
    /// <returns>How many were claimed.</returns>
    internal async Task<int> DispatchBatchAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<RadarDbContext>();
        var now = clock.GetUtcNow();

        // The claim moves next_attempt_at forward (a lease): another instance does not take these rows meanwhile, and if
        // this one dies they are due again when the lease ends.
        var lease = now + (Timeout * 2) + TimeSpan.FromSeconds(30);
        var batchSize = BatchSize;
        var claimed = await db.WebhookDeliveries
            .FromSql($"""
                UPDATE TOP ({batchSize}) radar.webhook_deliveries WITH (UPDLOCK, READPAST, ROWLOCK)
                SET next_attempt_at = {lease}
                OUTPUT inserted.*
                WHERE status = N'Pending' AND next_attempt_at <= {now}
                """)
            .IgnoreQueryFilters()
            .AsNoTracking()
            .ToListAsync(cancellationToken);
        if (claimed.Count == 0)
        {
            return 0;
        }

        // One slow receiver must not hold back the others: each application is served on its own, in parallel and with its
        // own scope. Within an application the deliveries stay in order.
        var budget = Timeout * 2;
        await Parallel.ForEachAsync(
            claimed.GroupBy(delivery => delivery.ApplicationId),
            new ParallelOptions { MaxDegreeOfParallelism = MaxParallelReceivers, CancellationToken = cancellationToken },
            (group, ct) => new ValueTask(DispatchReceiverAsync([.. group], now, budget, ct)));

        return claimed.Count;
    }

    private async Task DispatchReceiverAsync(IReadOnlyList<WebhookDelivery> deliveries, DateTimeOffset started, TimeSpan budget, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<RadarDbContext>();
        var applicationId = deliveries[0].ApplicationId;
        var application = await db.Applications.AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == applicationId, cancellationToken);

        for (var i = 0; i < deliveries.Count; i++)
        {
            // The lease of the claim is about to end: hand the rest back instead of attempting them after it expires.
            if (i > 0 && clock.GetUtcNow() - started >= budget)
            {
                await ReleaseAsync(db, [.. deliveries.Skip(i).Select(delivery => delivery.Id)], cancellationToken);
                return;
            }

            var outcome = await AttemptAsync(deliveries[i], application, cancellationToken);
            await RecordAsync(db, deliveries[i], outcome, cancellationToken);
        }
    }

    private async Task ReleaseAsync(RadarDbContext db, IReadOnlyList<Guid> ids, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        await db.WebhookDeliveries.IgnoreQueryFilters()
            .Where(candidate => ids.Contains(candidate.Id) && candidate.Status == WebhookStatus.Pending)
            .ExecuteUpdateAsync(set => set.SetProperty(candidate => candidate.NextAttemptAt, now), cancellationToken);
    }

    private async Task<DeliveryOutcome> AttemptAsync(WebhookDelivery delivery, ClientApplication? application, CancellationToken cancellationToken)
    {
        if (application is not { IsActive: true })
        {
            return DeliveryOutcome.Abandon("The application no longer exists or is not active.");
        }

        if (string.IsNullOrWhiteSpace(application.WebhookUrl)
            || !Uri.TryCreate(application.WebhookUrl, UriKind.Absolute, out var url)
            || !WebhookUrls.IsAllowed(url, options.Value.AllowLocalReceivers))
        {
            return DeliveryOutcome.Abandon("The application has no valid webhook URL.");
        }

        if (application.WebhookSecretRef is not { Length: > 0 } secretRef
            || !options.Value.Secrets.TryGetValue(secretRef, out var secret)
            || string.IsNullOrEmpty(secret))
        {
            LogMissingSecret(delivery.Id, application.Code, application.WebhookSecretRef);
            return DeliveryOutcome.Retry(null, $"The signing secret '{application.WebhookSecretRef}' is not configured (Radar:Webhooks:Secrets).");
        }

        var timestamp = clock.GetUtcNow().ToUnixTimeSeconds();
        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(delivery.Payload, Encoding.UTF8, "application/json"),
        };
        request.Headers.UserAgent.Add(new ProductInfoHeaderValue("Radar-Webhooks", "1.0"));
        List<string> secrets = [secret];
        if (options.Value.PreviousSecrets.TryGetValue(secretRef, out var previous) && !string.IsNullOrEmpty(previous) && previous != secret)
        {
            secrets.Add(previous);
        }

        request.Headers.Add(WebhookSigner.SignatureHeader, WebhookSigner.SignAll(secrets, timestamp, delivery.Payload));
        request.Headers.Add(WebhookSigner.KeyIdHeader, WebhookSigner.KeyIds(secrets));
        request.Headers.Add(WebhookSigner.TimestampHeader, timestamp.ToString(CultureInfo.InvariantCulture));
        request.Headers.Add(WebhookSigner.EventHeader, delivery.EventType);
        request.Headers.Add(WebhookSigner.DeliveryHeader, delivery.Id.ToString());

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(Timeout);
        try
        {
            using var response = await httpClients.CreateClient(HttpClientName)
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            var statusCode = (int)response.StatusCode;
            if (response.IsSuccessStatusCode)
            {
                return DeliveryOutcome.Delivered(statusCode);
            }

            var text = string.Create(CultureInfo.InvariantCulture, $"The application responded {statusCode}.");
            return WebhookRetryPolicy.IsPermanent(statusCode)
                ? DeliveryOutcome.Abandon(text + " The destination no longer exists; it is not retried.", statusCode)
                : DeliveryOutcome.Retry(statusCode, text, WebhookRetryPolicy.ParseRetryAfter(response.Headers.RetryAfter, clock.GetUtcNow()));
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return DeliveryOutcome.Retry(null, string.Create(CultureInfo.InvariantCulture, $"The application did not respond within {Timeout.TotalSeconds} seconds."));
        }
        catch (HttpRequestException exception)
        {
            LogConnectionFailed(delivery.Id, application.Code, exception);
            return DescribeFailure(exception);
        }
    }

    /// <summary>
    /// What is stored in <c>LastError</c> for a failed connection: a fixed text, never the message of the exception, which
    /// can carry what the remote host or the network said (it would turn the field into an oracle for internal hosts).
    /// </summary>
    internal static DeliveryOutcome DescribeFailure(HttpRequestException exception) =>
        exception.InnerException is BlockedWebhookAddressException
            ? DeliveryOutcome.Abandon("The webhook URL points to an address that Radar cannot call (it is not public).")
            : DeliveryOutcome.Retry(null, "Could not connect to the application.");

    private async Task RecordAsync(RadarDbContext db, WebhookDelivery delivery, DeliveryOutcome outcome, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var attempts = delivery.Attempts + 1;
        var error = ColumnLengths.Cut(outcome.Error, ColumnLengths.LastError);
        var pending = db.WebhookDeliveries.IgnoreQueryFilters()
            .Where(candidate => candidate.Id == delivery.Id && candidate.Status == WebhookStatus.Pending);

        if (outcome.Succeeded)
        {
            await pending.ExecuteUpdateAsync(
                    set => set
                        .SetProperty(candidate => candidate.Status, WebhookStatus.Delivered)
                        .SetProperty(candidate => candidate.Attempts, attempts)
                        .SetProperty(candidate => candidate.LastStatusCode, outcome.StatusCode)
                        .SetProperty(candidate => candidate.LastError, (string?)null)
                        .SetProperty(candidate => candidate.DeliveredAt, now),
                    cancellationToken);
            LogDelivered(delivery.Id, delivery.EventType, attempts);
            return;
        }

        var exhausted = outcome.Final || attempts >= Math.Max(1, options.Value.MaxAttempts);
        var status = exhausted ? WebhookStatus.Failed : WebhookStatus.Pending;
        var next = exhausted ? now : now + WebhookRetryPolicy.NextDelay(attempts, outcome.RetryAfter, Random.Shared.NextDouble());
        await pending.ExecuteUpdateAsync(
                set => set
                    .SetProperty(candidate => candidate.Status, status)
                    .SetProperty(candidate => candidate.Attempts, attempts)
                    .SetProperty(candidate => candidate.LastStatusCode, outcome.StatusCode)
                    .SetProperty(candidate => candidate.LastError, error)
                    .SetProperty(candidate => candidate.NextAttemptAt, next),
                cancellationToken);

        if (exhausted)
        {
            DeliveryMetrics.WebhooksFailed.Add(1);
            LogFailed(delivery.Id, delivery.EventType, attempts, error);
        }
        else
        {
            LogRetrying(delivery.Id, delivery.EventType, attempts, next, error);
        }
    }

    internal sealed record DeliveryOutcome(bool Succeeded, bool Final, int? StatusCode, string? Error, TimeSpan? RetryAfter = null)
    {
        public static DeliveryOutcome Delivered(int statusCode) => new(true, false, statusCode, null);

        public static DeliveryOutcome Retry(int? statusCode, string error, TimeSpan? retryAfter = null) => new(false, false, statusCode, error, retryAfter);

        public static DeliveryOutcome Abandon(string error, int? statusCode = null) => new(false, true, statusCode, error);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Webhook dispatcher started with {SecretCount} signing secret(s) configured")]
    private partial void LogStarted(int secretCount);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The webhook dispatcher is disabled (Radar:Webhooks:Enabled = false): the deliveries stay Pending")]
    private partial void LogDisabled();

    [LoggerMessage(Level = LogLevel.Information, Message = "Delivered webhook {DeliveryId} ({EventType}) at attempt {Attempts}")]
    private partial void LogDelivered(Guid deliveryId, string eventType, int attempts);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Webhook {DeliveryId} ({EventType}) failed at attempt {Attempts}; next attempt at {NextAttemptAt}: {Error}")]
    private partial void LogRetrying(Guid deliveryId, string eventType, int attempts, DateTimeOffset nextAttemptAt, string? error);

    [LoggerMessage(Level = LogLevel.Error, Message = "Webhook {DeliveryId} ({EventType}) abandoned after {Attempts} attempt(s): {Error}")]
    private partial void LogFailed(Guid deliveryId, string eventType, int attempts, string? error);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Webhook {DeliveryId}: application {ApplicationCode} has no signing secret configured for '{SecretRef}'")]
    private partial void LogMissingSecret(Guid deliveryId, string applicationCode, string? secretRef);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Webhook {DeliveryId}: could not connect to the application {ApplicationCode}")]
    private partial void LogConnectionFailed(Guid deliveryId, string applicationCode, Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "The webhook round failed; it is retried in the next round")]
    private partial void LogRoundFailed(Exception exception);
}
