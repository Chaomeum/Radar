using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Radar.Api.Domain.Monitoring;
using Radar.Api.Domain.Screening;
using Radar.Api.Infrastructure.Persistence;
using Radar.Api.Notifications;
using Radar.Api.Screening;
using Radar.Contracts;

namespace Radar.Api.Monitoring;

/// <summary>
/// Closes the runs whose screenings ended (or that ran out of time): compares each supplier with its previous screening, stores the
/// <see cref="SupplierChange"/> rows and the counts, and sends one summary through the <see cref="INotificationChannel"/>s. Everything is
/// done in one transaction that locks the run, so two instances never notify the same run twice.
/// </summary>
public sealed partial class MonitoringRunFinalizer(
    RadarDbContext db,
    IEnumerable<INotificationChannel> channels,
    IOptions<MonitoringOptions> options,
    TimeProvider clock,
    ILogger<MonitoringRunFinalizer> logger)
{
    private const int SnapshotBatch = 400;
    private const int MaxDetails = 20;

    /// <summary>Ids of the runs that are running.</summary>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The ids, oldest first.</returns>
    public Task<List<Guid>> OpenRunsAsync(CancellationToken cancellationToken)
    {
        db.ChangeTracker.Clear();
        return db.MonitoringRuns.IgnoreQueryFilters().AsNoTracking()
            .Where(run => run.Status == MonitoringRunStatus.Running)
            .OrderBy(run => run.StartedAt)
            .Select(run => run.Id)
            .Take(50)
            .ToListAsync(cancellationToken);
    }

    /// <summary>Closes the run when it can be closed.</summary>
    /// <param name="runId">The run.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>true when this call closed it.</returns>
    public async Task<bool> TryFinalizeAsync(Guid runId, CancellationToken cancellationToken)
    {
        var strategy = db.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(ct => FinalizeInTransactionAsync(runId, ct), cancellationToken);
    }

    private async Task<bool> FinalizeInTransactionAsync(Guid runId, CancellationToken cancellationToken)
    {
        db.ChangeTracker.Clear();
        var now = clock.GetUtcNow();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var run = await db.MonitoringRuns
            .FromSql($"SELECT * FROM radar.monitoring_runs WITH (UPDLOCK, READPAST, ROWLOCK) WHERE id = {runId} AND status = N'Running'")
            .IgnoreQueryFilters()
            .SingleOrDefaultAsync(cancellationToken);
        if (run is null)
        {
            return false;
        }

        var changes = await db.SupplierChanges.IgnoreQueryFilters().Where(change => change.MonitoringRunId == runId).ToListAsync(cancellationToken);
        var screeningIds = changes.Where(change => change.ScreeningId != null).Select(change => change.ScreeningId!.Value).ToList();
        var statuses = new Dictionary<Guid, ScreeningStatus>();
        var lastProgress = run.StartedAt;
        foreach (var batch in screeningIds.Chunk(SnapshotBatch))
        {
            foreach (var row in await db.ScreeningRequests.IgnoreQueryFilters().AsNoTracking().Where(screening => batch.Contains(screening.Id)).Select(screening => new { screening.Id, screening.Status, screening.RequestedAt, screening.CompletedAt }).ToListAsync(cancellationToken))
            {
                statuses[row.Id] = row.Status;
                var progress = row.CompletedAt ?? row.RequestedAt;
                lastProgress = progress > lastProgress ? progress : lastProgress;
            }
        }

        // A supplier not released yet (paced release) keeps the run open like one whose screening has not ended.
        var open = changes.Any(change => change.ChangeKind == SupplierChangeKind.Pending && (change.ScreeningId is not { } id || statuses.GetValueOrDefault(id) is ScreeningStatus.Pending or ScreeningStatus.Running));
        // A paced run lasts as long as its blocks need, so it only runs out of time when nothing was released or ended for that long.
        var since = options.Value.PacedRelease ? lastProgress : run.StartedAt;
        var timedOut = now - since > TimeSpan.FromMinutes(Math.Max(1, options.Value.RunTimeoutMinutes));
        if (open && !timedOut)
        {
            return false;
        }

        var finished = changes
            .Where(change => change.ChangeKind == SupplierChangeKind.Pending && change.ScreeningId is { } id && statuses.GetValueOrDefault(id) is ScreeningStatus.Completed or ScreeningStatus.CompletedWithErrors)
            .ToList();
        var snapshotIds = finished.Select(change => change.ScreeningId!.Value).Concat(finished.Where(change => change.PreviousScreeningId != null).Select(change => change.PreviousScreeningId!.Value)).Distinct().ToList();
        var snapshots = await LoadSnapshotsAsync(snapshotIds, cancellationToken);

        foreach (var change in changes.Where(change => change.ChangeKind == SupplierChangeKind.Pending))
        {
            Classify(change, finished.Contains(change), snapshots);
        }

        run.SuppliersTotal = changes.Count;
        run.SuppliersNewFindings = changes.Count(change => change.ChangeKind == SupplierChangeKind.NewFindings);
        run.SuppliersChanged = changes.Count(change => change.ChangeKind == SupplierChangeKind.Changed);
        run.SuppliersUnchanged = changes.Count(change => change.ChangeKind == SupplierChangeKind.Unchanged);
        run.SuppliersBaseline = changes.Count(change => change.ChangeKind == SupplierChangeKind.Baseline);
        run.SuppliersFailed = changes.Count(change => change.ChangeKind == SupplierChangeKind.Failed);
        run.Status = MonitoringRunStatus.Completed;
        run.CompletedAt = now;
        await NotifyAsync(run, changes, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        LogCompleted(run.Id, run.SuppliersNewFindings, run.SuppliersChanged, run.SuppliersUnchanged, run.SuppliersFailed);
        return true;
    }

    private static void Classify(SupplierChange change, bool completed, Dictionary<Guid, ScreeningSnapshot> snapshots)
    {
        if (!completed)
        {
            change.ChangeKind = SupplierChangeKind.Failed;
            change.ErrorCode ??= change.ScreeningId is null ? "SCREENING_NOT_CREATED" : "MONITORING_SCREENING_TIMEOUT";
            return;
        }

        var current = snapshots[change.ScreeningId!.Value];
        change.RiskLevel = current.Risk;
        if (current.Snapshot.AnsweredSources.Count == 0)
        {
            change.ChangeKind = SupplierChangeKind.Failed;
            change.ErrorCode = "NO_SOURCE_ANSWERED";
            return;
        }

        if (change.PreviousScreeningId is not { } previousId || !snapshots.TryGetValue(previousId, out var previous))
        {
            change.ChangeKind = SupplierChangeKind.Baseline;
            return;
        }

        var diff = FindingsDiff.ForMonitoring(previous.Snapshot, current.Snapshot, previous.PolicyKey, current.PolicyKey);
        if (diff.IncompatibleCoverage)
        {
            change.ErrorCode = "COVERAGE_NOT_COMPARABLE";
        }
        else if (diff.MissingUnverifiedCandidate)
        {
            change.ErrorCode = "UNVERIFIED_CANDIDATE_MISSING";
        }

        change.PreviousRiskLevel = previous.Risk;
        change.ChangeKind = diff.Kind;
        change.NewCount = diff.NewCount;
        change.ResolvedCount = diff.ResolvedCount;
        change.SeverityIncreasedCount = diff.SeverityIncreasedCount;
        if (diff.Changes.Count > 0)
        {
            change.Details = JsonSerializer.Serialize(diff.Changes.Take(MaxDetails), WebhookEvents.Options);
        }
    }

    private async Task NotifyAsync(MonitoringRun run, List<SupplierChange> changes, CancellationToken cancellationToken)
    {
        var settings = await db.MonitoringPlans.IgnoreQueryFilters().AsNoTracking()
            .Where(candidate => candidate.TenantId == run.TenantId && (run.ScheduleId != null ? candidate.Id == run.ScheduleId : candidate.IsDefault && candidate.DeletedAt == null))
            .SingleOrDefaultAsync(cancellationToken);
        var somethingToTell = run.SuppliersNewFindings + run.SuppliersChanged + run.SuppliersFailed > 0;
        if (settings is { NotifyOnlyOnChanges: true } && !somethingToTell)
        {
            return;
        }

        var tenantCode = await db.Tenants.AsNoTracking().Where(tenant => tenant.Id == run.TenantId).Select(tenant => tenant.Code).SingleAsync(cancellationToken);
        var changed = changes
            .Where(change => change.ChangeKind is SupplierChangeKind.NewFindings or SupplierChangeKind.Changed)
            .OrderByDescending(change => change.ChangeKind == SupplierChangeKind.NewFindings)
            .ThenBy(change => change.SupplierName, StringComparer.OrdinalIgnoreCase)
            .Select(Summary)
            .ToList();
        var now = run.CompletedAt ?? clock.GetUtcNow();
        var link = $"/monitoring/runs/{run.Id}";
        var data = new MonitoringRunCompletedData(
            run.Id,
            run.RunTrigger,
            run.StartedAt,
            now,
            run.SuppliersTotal,
            run.SuppliersNewFindings,
            run.SuppliersChanged,
            run.SuppliersUnchanged,
            run.SuppliersBaseline,
            run.SuppliersFailed,
            [.. changed.Take(Math.Max(0, options.Value.MaxSuppliersInSummary))],
            run.ScheduleId,
            run.ScheduleName,
            run.ScopeLabel);

        var messages = new List<NotificationMessage> { new(run.TenantId, tenantCode, run.ApplicationId, NotificationTypes.MonitoringRunCompleted, run.Id, now, data, link, [.. changes.Where(change => change.ChangeKind is SupplierChangeKind.NewFindings or SupplierChangeKind.Changed)]) };
        messages.AddRange(changed.Take(Math.Max(0, options.Value.MaxSupplierEventsPerRun)).Select(summary =>
            new NotificationMessage(run.TenantId, tenantCode, run.ApplicationId, NotificationTypes.SupplierFindingsChanged, run.Id, now, new SupplierFindingsChangedData(run.Id, summary), link)));
        foreach (var message in messages)
        {
            foreach (var channel in channels.Where(channel => channel.Handles(message.Type)))
            {
                await channel.PublishAsync(message, cancellationToken);
            }
        }
    }

    private static SupplierChangeSummary Summary(SupplierChange change) =>
        new(change.SupplierId, change.SupplierName, change.ChangeKind, change.PreviousRiskLevel, change.RiskLevel, change.NewCount, change.ResolvedCount, change.SeverityIncreasedCount, change.ScreeningId);

    private async Task<Dictionary<Guid, ScreeningSnapshot>> LoadSnapshotsAsync(List<Guid> screeningIds, CancellationToken cancellationToken)
    {
        var result = new Dictionary<Guid, ScreeningSnapshot>();
        foreach (var batch in screeningIds.Chunk(SnapshotBatch))
        {
            var policies = await db.ScreeningRequests.IgnoreQueryFilters().AsNoTracking()
                .Where(request => batch.Contains(request.Id))
                .Select(request => new { request.Id, request.PolicyKey, request.SelectedCount, request.NotApplicableJson, Planned = request.Searches.Count })
                .ToDictionaryAsync(request => request.Id, cancellationToken);
            var searches = await db.SourceSearches.IgnoreQueryFilters().AsNoTracking()
                .Where(search => batch.Contains(search.ScreeningRequestId) && search.Status == SearchStatus.Completed && search.SourceResultId != null)
                .Join(db.SourceResults.IgnoreQueryFilters().AsNoTracking(),
                    search => search.SourceResultId!.Value,
                    result => result.Id,
                    (search, result) => new { search.ScreeningRequestId, ResultId = result.Id, SourceCode = search.Source!.Code, search.FromCache, result.IsPartial })
                .ToListAsync(cancellationToken);
            var resultIds = searches.Select(search => search.ResultId).Distinct().ToList();
            var findings = new List<(Guid ResultId, Finding Finding)>();
            foreach (var resultBatch in resultIds.Chunk(SnapshotBatch))
            {
                var rows = await db.Findings.IgnoreQueryFilters().AsNoTracking().Where(finding => resultBatch.Contains(finding.SourceResultId)).ToListAsync(cancellationToken);
                findings.AddRange(rows.Select(row => (row.SourceResultId, row)));
            }

            var byResult = findings.ToLookup(pair => pair.ResultId, pair => pair.Finding);
            foreach (var id in batch)
            {
                var own = searches.Where(search => search.ScreeningRequestId == id).ToList();
                var facts = new List<FindingFact>();
                var severities = new List<string?>();
                foreach (var search in own)
                {
                    foreach (var finding in byResult[search.ResultId])
                    {
                        facts.Add(new FindingFact(
                            search.SourceCode,
                            FindingFingerprint.Compute(search.SourceCode, finding.FindingType, finding.MatchedName, finding.MatchedDocument, finding.EventDate, finding.Url, finding.Description),
                            finding.FindingType,
                            finding.MatchedName,
                            finding.Severity)
                        {
                            IdentityPending = IdentityEvidence.NeedsReview(
                                IdentityEvidence.For(search.SourceCode, finding.MatchedName, finding.MatchedDocument)),
                        });
                        severities.Add(finding.Severity);
                    }
                }

                var answered = own.Select(search => search.SourceCode).ToHashSet(StringComparer.Ordinal);
                var partial = own.Where(search => search.IsPartial).Select(search => search.SourceCode).ToHashSet(StringComparer.Ordinal);
                var policy = policies.GetValueOrDefault(id);
                var excluded = NotApplicableSource.FromJson(policy?.NotApplicableJson);
                var verified = policy is not null && excluded is not null && policy.SelectedCount == policy.Planned + excluded.Count &&
                    answered.Count == policy.Planned && !own.Any(s => s.FromCache);
                result[id] = new ScreeningSnapshot(new FindingsSnapshot(facts, answered, partial), RiskLevels.From(severities),
                    verified ? policy?.PolicyKey : null);
            }
        }

        return result;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Monitoring run {RunId} completed: {NewFindings} with new findings, {Changed} changed, {Unchanged} unchanged, {Failed} failed")]
    private partial void LogCompleted(Guid runId, int newFindings, int changed, int unchanged, int failed);
}
