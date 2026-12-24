using System.Data;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Confluent.Kafka;
using FvIntegrityAi.Chassis.Messaging.Kafka;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Radar.Api.Domain.Screening;
using Radar.Api.Infrastructure.Persistence;
using Radar.Api.Notifications;
using Radar.Api.Screening;
using Radar.Contracts;

namespace Radar.Api.Infrastructure.Messaging;

/// <summary>
/// Publishes to Kafka the messages that the API saved in <c>radar.outbox_messages</c> in the same transaction as the
/// screening, so a request is never lost between the database and the broker. Delivery is at least once: the workers
/// and the ingestor tolerate duplicates.
/// </summary>
public sealed partial class OutboxRelay(
    IServiceScopeFactory scopes,
    IOptions<KafkaOptions> kafka,
    IOptions<OutboxOptions> options,
    TimeProvider clock,
    ILogger<OutboxRelay> logger,
    Func<OutboxMessage, CancellationToken, Task>? publish = null,
    IOptions<MaintenanceOptions>? maintenance = null,
    IOptions<WebhookOptions>? webhooks = null) : BackgroundService
{
    private readonly Lazy<IProducer<string, string>> _producer = new(() => CreateProducer(kafka.Value, options.Value));

    private readonly IOutboxDispatchPolicy _policy = options.Value.DispatchPolicy switch
    {
        OutboxDispatchMode.Priority => new PriorityDispatchPolicy(options.Value.BulkShare),
        OutboxDispatchMode.PriorityFair => new PriorityFairDispatchPolicy(options.Value.BulkShare),
        _ => new FifoDispatchPolicy(),
    };

    /// <inheritdoc />
    public override void Dispose()
    {
        if (_producer.IsValueCreated)
        {
            _producer.Value.Flush(TimeSpan.FromSeconds(10));
            _producer.Value.Dispose();
        }

        base.Dispose();
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var settings = options.Value;
        if (!settings.Enabled)
        {
            LogDisabled();
            return;
        }

        var batchSize = Math.Clamp(settings.BatchSize, 1, 500);
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(Math.Max(100, settings.PollIntervalMilliseconds)), clock);
        LogStarted(batchSize, settings.DispatchPolicy);
        do
        {
            try
            {
                // Drain the outbox while full batches come out; then wait for the next tick.
                while (await PublishBatchAsync(batchSize, stoppingToken) == batchSize)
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

    private static IProducer<string, string> CreateProducer(KafkaOptions kafka, OutboxOptions outbox) =>
        new ProducerBuilder<string, string>(new ProducerConfig
        {
            BootstrapServers = kafka.BootstrapServers,
            ClientId = kafka.ClientId,
            Acks = Acks.All,
            EnableIdempotence = true,
            MessageTimeoutMs = Math.Clamp(outbox.PublishTimeoutSeconds, 5, 300) * 1000,
        }).Build();

    /// <summary>Publishes one batch of the outbox.</summary>
    /// <returns>How many rows the round took from the outbox, which tells the caller whether to go on without waiting.</returns>
    internal async Task<int> PublishBatchAsync(int batchSize, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<RadarDbContext>();
        var strategy = db.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(
            (Db: db, BatchSize: batchSize),
            (_, state, ct) => PublishInTransactionAsync(state.Db, state.BatchSize, ct),
            verifySucceeded: null,
            cancellationToken);
    }

    private async Task<int> PublishInTransactionAsync(RadarDbContext db, int batchSize, CancellationToken cancellationToken)
    {
        db.ChangeTracker.Clear();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        // READPAST lets several API instances share the outbox without publishing the same row twice. The search messages of
        // a source that already runs at its limit are left out of the read (ApplySourceLimitsAsync makes the exact check).
        var enforce = options.Value.EnforceSourceConcurrency;
        var batch = await _policy.TakeAsync(db, batchSize, enforce, cancellationToken);
        if (batch.Count == 0)
        {
            return 0;
        }

        var taken = batch.Count;
        var now = clock.GetUtcNow();
        var fromDispatch = maintenance?.Value.DeadlineFromDispatch == true;
        if (fromDispatch)
        {
            // Message Expiration: a request past its deadline would only be discarded by the worker; it is closed here instead.
            var overdue = batch.Where(message => DeadlineOf(message) <= now).ToList();
            if (overdue.Count > 0)
            {
                await ExpireUnpublishedAsync(db, overdue, now, cancellationToken);
                batch = [.. batch.Except(overdue)];
                if (batch.Count == 0)
                {
                    await transaction.CommitAsync(cancellationToken);
                    return taken;
                }
            }
        }

        var toSend = batch;
        if (enforce && batch.Any(message => message.SourceSearchId is not null))
        {
            if (!await TryTakeDispatchLockAsync(db, cancellationToken))
            {
                // Another API instance is releasing searches now; this round is skipped and retried on the next tick.
                return 0;
            }

            toSend = await ApplySourceLimitsAsync(db, batch, cancellationToken);
            if (toSend.Count == 0)
            {
                return 0;
            }
        }

        var published = new List<OutboxMessage>(toSend.Count);
        var failed = new List<(OutboxMessage Message, KafkaException Exception)>();
        var executionMinutes = Math.Max(1, maintenance?.Value.SearchTimeoutMinutes ?? 15);
        foreach (var message in toSend)
        {
            // From here the search has its execution time, whatever it waited in the outbox.
            var queuedPayload = message.Payload;
            if (fromDispatch && DeadlineOf(message) is not null)
            {
                message.Payload = WithDeadline(queuedPayload, now.AddMinutes(executionMinutes));
            }

            try
            {
                await SendAsync(message, cancellationToken);
            }
            catch (KafkaException exception)
            {
                message.Payload = queuedPayload;
                failed.Add((message, exception));
                // Nothing published and several failures in a row: it looks like an outage, not a poison message. Stop
                // instead of waiting for the timeout of every row.
                if (published.Count == 0 && failed.Count >= MaxConsecutiveFailures)
                {
                    break;
                }

                continue;
            }

            message.Attempts++;
            message.PublishedAt = clock.GetUtcNow();
            message.LastError = null;
            published.Add(message);
        }

        // A message that fails while the others of its round get through is the problem, not the broker: it counts toward
        // being parked. When nothing got through, the attempts are not counted and the round is simply retried.
        var brokerHealthy = published.Count > 0;
        var maxAttempts = Math.Max(1, options.Value.MaxAttempts);
        foreach (var (message, exception) in failed)
        {
            message.LastError = ColumnLengths.Cut(exception.Message, ColumnLengths.LastError);
            if (brokerHealthy)
            {
                message.Attempts++;
            }

            if (brokerHealthy && message.Attempts >= maxAttempts)
            {
                message.ParkedAt = clock.GetUtcNow();
                DeliveryMetrics.OutboxParked.Add(1, new KeyValuePair<string, object?>("topic", message.Topic));
                LogParked(exception, message.Id, message.Topic, message.Attempts);
            }
            else
            {
                LogPublishFailed(exception, message.Id, message.Topic, message.Attempts);
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        await MarkRunningAsync(db, published, cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        if (published.Count > 0)
        {
            LogPublished(published.Count);
        }

        return failed.Count == 0 && toSend.Count == batch.Count ? taken : 0;
    }

    /// <summary>The deadline in a search request, null for the other messages or when it has none.</summary>
    private static DateTimeOffset? DeadlineOf(OutboxMessage message)
    {
        if (message.SourceSearchId is null || message.EventType != EventTypes.SearchRequested)
        {
            return null;
        }

        try
        {
            return JsonNode.Parse(message.Payload) is JsonObject json
                && json[DeadlineProperty] is JsonValue value
                && value.TryGetValue<DateTimeOffset>(out var deadline)
                ? deadline
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>The payload with its deadline replaced; the rest of the message is kept as it was written.</summary>
    private static string WithDeadline(string payload, DateTimeOffset deadline)
    {
        var json = (JsonObject)JsonNode.Parse(payload)!;
        json[DeadlineProperty] = deadline;
        return json.ToJsonString(ContractJson.Options);
    }

    /// <summary>
    /// Closes the searches whose request is past its deadline: the outbox rows are removed and the searches end Expired, with
    /// their screening completed when they were its last ones. The outbox rows are already locked, so the screenings are
    /// locked after them, in the same order as the maintenance.
    /// </summary>
    private async Task ExpireUnpublishedAsync(RadarDbContext db, List<OutboxMessage> overdue, DateTimeOffset now, CancellationToken cancellationToken)
    {
        db.OutboxMessages.RemoveRange(overdue);
        var searchIds = overdue.Select(message => message.SourceSearchId!.Value).ToList();
        var screenings = await db.SourceSearches.IgnoreQueryFilters().AsNoTracking()
            .Where(search => searchIds.Contains(search.Id))
            .Select(search => new { search.Id, search.ScreeningRequestId })
            .ToListAsync(cancellationToken);

        var expired = 0;
        foreach (var group in screenings.GroupBy(search => search.ScreeningRequestId))
        {
            var screening = await ScreeningLocks.LockAsync(db, group.Key, cancellationToken);
            var ids = group.Select(search => search.Id).ToList();
            var searches = await db.SourceSearches.IgnoreQueryFilters()
                .Where(search => ids.Contains(search.Id) && search.Status == SearchStatus.Pending)
                .ToListAsync(cancellationToken);
            foreach (var search in searches)
            {
                SearchExpiry.Expire(search, SearchExpiry.NotDispatched, now);
            }

            await db.SaveChangesAsync(cancellationToken);
            if (screening is not null && await ScreeningCompletion.TryCompleteAsync(db, screening, now, cancellationToken, webhooks?.Value.PublicBaseUrl))
            {
                await db.SaveChangesAsync(cancellationToken);
            }

            expired += searches.Count;
        }

        await db.SaveChangesAsync(cancellationToken);
        if (expired > 0)
        {
            PipelineMetrics.SearchesExpired.Add(expired);
            LogExpiredBeforeDispatch(expired);
        }
    }

    private const string DeadlineProperty = "expiresAt";

    /// <summary>
    /// Takes, for the rest of the transaction, the lock that serialises the release of searches among API instances, so two of
    /// them cannot both see a free slot. It does not wait: the instance that does not get it skips the round.
    /// </summary>
    private static async Task<bool> TryTakeDispatchLockAsync(RadarDbContext db, CancellationToken cancellationToken)
    {
        var result = new SqlParameter("@result", SqlDbType.Int) { Direction = ParameterDirection.Output };
        await db.Database.ExecuteSqlRawAsync(
            "EXEC @result = sys.sp_getapplock @Resource = N'radar.outbox.dispatch', @LockMode = N'Exclusive', @LockOwner = N'Transaction', @LockTimeout = 0;",
            [result],
            cancellationToken);
        return result.Value is int status && status >= 0;
    }

    /// <summary>
    /// Keeps, in order, the messages whose source has a free slot: the searches in <see cref="SearchStatus.Running"/> (released
    /// and not answered yet) plus those kept in this round stay under the <c>maxConcurrency</c> of the catalog. The count is
    /// global because every worker reads what this relay releases, whatever the number of replicas (D-10). The others stay in
    /// the outbox, untouched, until a running search ends.
    /// </summary>
    private static async Task<List<OutboxMessage>> ApplySourceLimitsAsync(RadarDbContext db, List<OutboxMessage> batch, CancellationToken cancellationToken)
    {
        var searchIds = batch.Where(message => message.SourceSearchId is not null).Select(message => message.SourceSearchId!.Value).ToList();
        var sourceOf = (await db.SourceSearches.IgnoreQueryFilters().AsNoTracking()
            .Where(search => searchIds.Contains(search.Id))
            .Select(search => new { search.Id, search.SourceId, search.Source!.Code, search.Source.MaxConcurrency })
            .ToListAsync(cancellationToken)).ToDictionary(search => search.Id);
        var sourceIds = sourceOf.Values.Select(search => search.SourceId).Distinct().ToList();
        var running = (await db.SourceSearches.IgnoreQueryFilters().AsNoTracking()
            .Where(search => search.Status == SearchStatus.Running && sourceIds.Contains(search.SourceId))
            .GroupBy(search => search.SourceId)
            .Select(group => new { SourceId = group.Key, Running = group.Count() })
            .ToListAsync(cancellationToken)).ToDictionary(row => row.SourceId, row => row.Running);

        var kept = new List<OutboxMessage>(batch.Count);
        foreach (var message in batch)
        {
            if (message.SourceSearchId is not { } searchId || !sourceOf.TryGetValue(searchId, out var search))
            {
                kept.Add(message);
                continue;
            }

            var inFlight = running.GetValueOrDefault(search.SourceId);
            if (inFlight >= search.MaxConcurrency)
            {
                DeliveryMetrics.SearchesDeferred.Add(1, new KeyValuePair<string, object?>("source", search.Code));
                continue;
            }

            running[search.SourceId] = inFlight + 1;
            kept.Add(message);
        }

        return kept;
    }

    private async Task MarkRunningAsync(RadarDbContext db, IReadOnlyList<OutboxMessage> published, CancellationToken cancellationToken)
    {
        var searchIds = published.Where(message => message.SourceSearchId is not null).Select(message => message.SourceSearchId!.Value).ToList();
        if (searchIds.Count == 0)
        {
            return;
        }

        var now = clock.GetUtcNow();
        var screeningIds = await db.SourceSearches.IgnoreQueryFilters().AsNoTracking()
            .Where(search => searchIds.Contains(search.Id))
            .Select(search => search.ScreeningRequestId)
            .Distinct()
            .ToListAsync(cancellationToken);

        // Screenings first and searches after: the same order in which the ingestor locks them, to avoid deadlocks.
        await db.ScreeningRequests.IgnoreQueryFilters()
            .Where(screening => screeningIds.Contains(screening.Id) && screening.Status == ScreeningStatus.Pending)
            .ExecuteUpdateAsync(set => set.SetProperty(screening => screening.Status, ScreeningStatus.Running), cancellationToken);
        await db.SourceSearches.IgnoreQueryFilters()
            .Where(search => searchIds.Contains(search.Id) && search.Status == SearchStatus.Pending)
            .ExecuteUpdateAsync(
                set => set
                    .SetProperty(search => search.Status, SearchStatus.Running)
                    .SetProperty(search => search.StartedAt, now)
                    .SetProperty(search => search.Attempts, search => search.Attempts + 1),
                cancellationToken);
    }

    private const int MaxConsecutiveFailures = 3;

    private Task SendAsync(OutboxMessage message, CancellationToken cancellationToken) =>
        publish is null ? ProduceAsync(message, cancellationToken) : publish(message, cancellationToken);

    private async Task ProduceAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        using var span = MessagingTelemetry.StartSend(message.Topic, message.Id.ToString(), message.MessageKey, message.EventType, message.TraceParent);
        var headers = new Headers
        {
            { EventTypes.EventIdHeader, Encoding.UTF8.GetBytes(message.Id.ToString()) },
            { EventTypes.EventTypeHeader, Encoding.UTF8.GetBytes(message.EventType) },
        };
        MessagingTelemetry.Inject(span, headers);
        await _producer.Value.ProduceAsync(
            message.Topic,
            new Message<string, string> { Key = message.MessageKey, Value = message.Payload, Headers = headers },
            cancellationToken);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Outbox relay started with batches of {BatchSize} and the {DispatchPolicy} dispatch policy")]
    private partial void LogStarted(int batchSize, OutboxDispatchMode dispatchPolicy);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The outbox relay is disabled (Radar:Outbox:Enabled = false): the searches stay Pending until it is enabled")]
    private partial void LogDisabled();

    [LoggerMessage(Level = LogLevel.Debug, Message = "Published {Count} outbox message(s)")]
    private partial void LogPublished(int count);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Expired {Count} search(es) whose request reached its deadline before it was published")]
    private partial void LogExpiredBeforeDispatch(int count);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not publish outbox message {MessageId} to {Topic} (attempt {Attempts}); it is retried in the next round")]
    private partial void LogPublishFailed(Exception exception, Guid messageId, string topic, int attempts);

    [LoggerMessage(Level = LogLevel.Error, Message = "Outbox message {MessageId} for {Topic} parked after {Attempts} failed attempts; it is not published until it is replayed (POST admin/outbox/{MessageId}/replay on the versioned API)")]
    private partial void LogParked(Exception exception, Guid messageId, string topic, int attempts);

    [LoggerMessage(Level = LogLevel.Error, Message = "The outbox round failed; it is retried in the next round")]
    private partial void LogRoundFailed(Exception exception);
}
