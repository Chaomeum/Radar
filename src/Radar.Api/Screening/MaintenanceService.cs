using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Radar.Api.Domain.Screening;
using Radar.Api.Infrastructure.Messaging;
using Radar.Api.Infrastructure.Persistence;
using Radar.Api.Notifications;
using Radar.Contracts;

namespace Radar.Api.Screening;

/// <summary>
/// Closes what nobody else will close: a search whose worker never answered (it died, or Kafka was down) becomes Expired
/// so its screening can complete, and the published outbox messages are purged after their retention.
/// </summary>
public sealed partial class MaintenanceService(
    IServiceScopeFactory scopes,
    IOptions<MaintenanceOptions> options,
    IOptions<OutboxOptions> outbox,
    TimeProvider clock,
    ILogger<MaintenanceService> logger,
    IOptions<WebhookOptions>? webhooks = null) : BackgroundService
{
    private const int MaxSearchesPerRound = 500;

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var settings = options.Value;
        if (!settings.Enabled)
        {
            LogDisabled();
            return;
        }

        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(Math.Max(5, settings.IntervalSeconds)), clock);
        LogStarted(TimeoutMinutes);
        do
        {
            try
            {
                await RunOnceAsync(stoppingToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                LogRoundFailed(exception);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private int TimeoutMinutes => Math.Max(1, options.Value.SearchTimeoutMinutes);

    private int QueueTimeoutMinutes => Math.Max(1, options.Value.QueueTimeoutMinutes);

    /// <summary>
    /// The open searches past their deadline. With <see cref="MaintenanceOptions.DeadlineFromDispatch"/> a queued search has the
    /// queue deadline and a running one the execution deadline from its dispatch; otherwise both count from the creation.
    /// </summary>
    private Expression<Func<SourceSearch, bool>> Overdue(DateTimeOffset now)
    {
        var run = now.AddMinutes(-TimeoutMinutes);
        if (!options.Value.DeadlineFromDispatch)
        {
            return search => (search.Status == SearchStatus.Pending || search.Status == SearchStatus.Running) && search.CreatedAt <= run;
        }

        var queue = now.AddMinutes(-QueueTimeoutMinutes);
        return search => (search.Status == SearchStatus.Pending && search.CreatedAt <= queue)
            || (search.Status == SearchStatus.Running && (search.StartedAt ?? search.CreatedAt) <= run);
    }

    /// <summary>One round: expires the overdue searches and purges the outbox.</summary>
    internal async Task<MaintenanceRound> RunOnceAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<RadarDbContext>();
        var timeoutMinutes = TimeoutMinutes;

        var overdue = await db.SourceSearches.IgnoreQueryFilters().AsNoTracking()
            .Where(Overdue(clock.GetUtcNow()))
            .OrderBy(search => search.CreatedAt)
            .Take(MaxSearchesPerRound)
            .Select(search => new { search.Id, search.ScreeningRequestId })
            .ToListAsync(cancellationToken);

        var expired = 0;
        var completed = 0;
        var discarded = 0;
        foreach (var group in overdue.GroupBy(row => row.ScreeningRequestId))
        {
            var outcome = await ExpireAsync(db, group.Key, [.. group.Select(row => row.Id)], cancellationToken);
            expired += outcome.Expired;
            discarded += outcome.Discarded;
            completed += outcome.Completed ? 1 : 0;
        }

        var purged = await PurgeOutboxAsync(db, cancellationToken);
        var releasedKeys = await ReleaseIdempotencyKeysAsync(db, cancellationToken);
        var purgedCalls = await PurgeSourceCallsAsync(db, cancellationToken);
        if (purgedCalls > 0)
        {
            LogCallsPurged(purgedCalls);
        }

        if (releasedKeys > 0)
        {
            LogKeysReleased(releasedKeys);
        }

        if (expired > 0)
        {
            PipelineMetrics.SearchesExpired.Add(expired);
            LogExpired(expired, timeoutMinutes, completed, discarded);
        }

        if (purged > 0)
        {
            LogPurged(purged);
        }

        return new MaintenanceRound(expired, completed, discarded, purged, releasedKeys);
    }

    /// <summary>Forgets the idempotency keys older than the retention; the screening itself stays.</summary>
    private Task<int> ReleaseIdempotencyKeysAsync(RadarDbContext db, CancellationToken cancellationToken)
    {
        var cutoff = clock.GetUtcNow().AddHours(-Math.Max(1, options.Value.IdempotencyKeyRetentionHours));
        return db.ScreeningRequests.IgnoreQueryFilters()
            .Where(screening => screening.IdempotencyKey != null && screening.RequestedAt < cutoff)
            .ExecuteUpdateAsync(setters => setters.SetProperty(screening => screening.IdempotencyKey, (string?)null), cancellationToken);
    }

    private Task<(int Expired, bool Completed, int Discarded)> ExpireAsync(
        RadarDbContext db,
        Guid screeningId,
        IReadOnlyList<Guid> searchIds,
        CancellationToken cancellationToken)
    {
        var strategy = db.Database.CreateExecutionStrategy();
        return strategy.ExecuteAsync(
            (Db: db, ScreeningId: screeningId, SearchIds: searchIds),
            (_, state, ct) => ExpireInTransactionAsync(state.Db, state.ScreeningId, state.SearchIds, ct),
            verifySucceeded: null,
            cancellationToken);
    }

    private async Task<(int Expired, bool Completed, int Discarded)> ExpireInTransactionAsync(
        RadarDbContext db,
        Guid screeningId,
        IReadOnlyList<Guid> searchIds,
        CancellationToken cancellationToken)
    {
        db.ChangeTracker.Clear();
        var now = clock.GetUtcNow();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        // The outbox before the screening, in the same order as the relay (it locks its outbox rows first); the inverse
        // order deadlocks with it. A request still unpublished is discarded, so no worker runs an expired search.
        var outboxIds = searchIds.Select(id => (Guid?)id).ToList();
        var discarded = await db.OutboxMessages
            .Where(message => message.PublishedAt == null && outboxIds.Contains(message.SourceSearchId))
            .ExecuteDeleteAsync(cancellationToken);

        var screening = await ScreeningLocks.LockAsync(db, screeningId, cancellationToken);
        if (screening is null)
        {
            await transaction.CommitAsync(cancellationToken);
            return (0, false, discarded);
        }

        // Reloaded under the lock and checked again: the ingestor may have closed some of them, or the relay dispatched them
        // while this round waited for their outbox rows.
        var searches = await db.SourceSearches.IgnoreQueryFilters()
            .Where(search => searchIds.Contains(search.Id))
            .Where(Overdue(now))
            .ToListAsync(cancellationToken);
        var queued = options.Value.DeadlineFromDispatch ? SearchExpiry.Queued(QueueTimeoutMinutes) : null;
        var noAnswer = SearchExpiry.NoAnswer(TimeoutMinutes);
        foreach (var search in searches)
        {
            SearchExpiry.Expire(search, search.Status == SearchStatus.Pending && queued is not null ? queued : noAnswer, now);
        }

        await db.SaveChangesAsync(cancellationToken);
        var completed = await ScreeningCompletion.TryCompleteAsync(db, screening, now, cancellationToken, webhooks?.Value.PublicBaseUrl);
        if (completed)
        {
            await db.SaveChangesAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return (searches.Count, completed, discarded);
    }

    private Task<int> PurgeSourceCallsAsync(RadarDbContext db, CancellationToken cancellationToken)
    {
        var cutoff = clock.GetUtcNow().AddDays(-Math.Max(1, options.Value.SourceCallRetentionDays));
        return db.SourceSearchCalls.IgnoreQueryFilters()
            .Where(call => call.CreatedAt < cutoff)
            .ExecuteDeleteAsync(cancellationToken);
    }

    private Task<int> PurgeOutboxAsync(RadarDbContext db, CancellationToken cancellationToken)
    {
        var cutoff = clock.GetUtcNow().AddDays(-Math.Max(1, outbox.Value.RetentionDays));
        return db.OutboxMessages
            .Where(message => message.PublishedAt != null && message.PublishedAt < cutoff)
            .ExecuteDeleteAsync(cancellationToken);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Maintenance started: searches expire after {TimeoutMinutes} minutes")]
    private partial void LogStarted(int timeoutMinutes);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Maintenance is disabled (Radar:Maintenance:Enabled = false): searches without an answer are never expired")]
    private partial void LogDisabled();

    [LoggerMessage(Level = LogLevel.Warning, Message = "Expired {Count} search(es) without an answer after {TimeoutMinutes} minutes; {Completed} screening(s) completed and {Discarded} unpublished request(s) discarded")]
    private partial void LogExpired(int count, int timeoutMinutes, int completed, int discarded);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Released {Count} expired idempotency key(s)")]
    private partial void LogKeysReleased(int count);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Purged {Count} source call log row(s) past their retention")]
    private partial void LogCallsPurged(int count);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Purged {Count} published outbox message(s)")]
    private partial void LogPurged(int count);

    [LoggerMessage(Level = LogLevel.Error, Message = "The maintenance round failed; it is retried in the next round")]
    private partial void LogRoundFailed(Exception exception);
}
