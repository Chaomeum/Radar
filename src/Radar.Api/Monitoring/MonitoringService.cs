using System.Linq.Expressions;
using System.Text.Json;
using FvIntegrityAi.Chassis.Errors;
using FvIntegrityAi.Chassis.Pagination;
using FvIntegrityAi.Chassis.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Radar.Api.Domain.Monitoring;
using Radar.Api.Infrastructure.Persistence;
using Radar.Api.Notifications;

namespace Radar.Api.Monitoring;

/// <summary>The monitoring runs of the current tenant: starting one by hand and reading them with what changed for each supplier.</summary>
public sealed class MonitoringService(RadarDbContext db, PageRequestFactory pages, MonitoringRunStarter starter, IOptions<MonitoringOptions> options, MonitoringLaunchSignal signal)
{
    private static readonly SortPolicy RunSorting = new(["startedAt"], new SortOrder("startedAt", SortDirection.Desc));
    private static readonly SortPolicy ChangeSorting = new(["supplierName", "kind"], new SortOrder("supplierName", SortDirection.Asc));

    private static readonly Dictionary<string, Expression<Func<MonitoringRun, object>>> RunSortMap = new(StringComparer.Ordinal)
    {
        ["startedAt"] = run => run.StartedAt,
    };

    private static readonly Dictionary<string, Expression<Func<SupplierChange, object>>> ChangeSortMap = new(StringComparer.Ordinal)
    {
        ["supplierName"] = change => change.SupplierName,
        ["kind"] = change => change.ChangeKind,
    };

    /// <summary>
    /// Starts a run now. It creates its screenings in the request, or, with <see cref="MonitoringOptions.LaunchInBackground"/>, only claims it
    /// and leaves the launch to the scheduler, so the run is returned in Starting.
    /// </summary>
    /// <param name="scheduleId">The schedule to review; null for the whole portfolio.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    public async Task<MonitoringRunView> RunNowAsync(Guid? scheduleId, CancellationToken cancellationToken)
    {
        var id = await starter.ClaimManualAsync(scheduleId, cancellationToken);
        if (options.Value.LaunchInBackground)
        {
            signal.Notify();
        }
        else
        {
            await starter.LaunchAsync(id, cancellationToken);
        }

        return await GetAsync(id, cancellationToken);
    }

    /// <summary>Lists the runs, the latest first.</summary>
    public async Task<Page<MonitoringRunView>> ListAsync(PageCriteria criteria, Guid? scheduleId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(criteria);
        var request = pages.ToPageRequest(criteria, RunSorting);
        var runs = db.MonitoringRuns.AsNoTracking();
        if (scheduleId is { } filter)
        {
            runs = runs.Where(run => run.ScheduleId == filter);
        }

        var page = await runs.ToPageAsync(request, RunSortMap, run => run.Id, cancellationToken);
        var emails = await EmailCountsAsync(page.Content.Select(run => run.Id).ToList(), cancellationToken);
        return page.Map(run => WithEmails(View(run), emails));
    }

    /// <summary>Returns a run.</summary>
    public async Task<MonitoringRunView> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var run = await db.MonitoringRuns.AsNoTracking().SingleOrDefaultAsync(candidate => candidate.Id == id, cancellationToken) ?? throw NotFound(id);
        return WithEmails(View(run), await EmailCountsAsync([id], cancellationToken));
    }

    /// <summary>Lists what changed for each supplier of a run.</summary>
    public async Task<Page<SupplierChangeView>> ListChangesAsync(Guid runId, PageCriteria criteria, SupplierChangeKind? kind, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(criteria);
        if (!await db.MonitoringRuns.AnyAsync(run => run.Id == runId, cancellationToken))
        {
            throw NotFound(runId);
        }

        var request = pages.ToPageRequest(criteria, ChangeSorting);
        var query = db.SupplierChanges.AsNoTracking().Where(change => change.MonitoringRunId == runId);
        if (kind is { } value)
        {
            query = query.Where(change => change.ChangeKind == value);
        }

        var page = await query.ToPageAsync(request, ChangeSortMap, change => change.Id, cancellationToken);
        return page.Map(View);
    }

    private static MonitoringRunView WithEmails(MonitoringRunView view, Dictionary<Guid, EmailCount> emails) =>
        emails.TryGetValue(view.Id, out var count) ? view with { EmailsTotal = count.Total, EmailsSent = count.Sent, EmailsPending = count.Pending, EmailsFailed = count.Failed } : view;

    private async Task<Dictionary<Guid, EmailCount>> EmailCountsAsync(List<Guid> runIds, CancellationToken cancellationToken) =>
        runIds.Count == 0
            ? []
            : await db.EmailDeliveries.AsNoTracking()
                .Where(delivery => delivery.MonitoringRunId != null && runIds.Contains(delivery.MonitoringRunId.Value))
                .GroupBy(delivery => delivery.MonitoringRunId!.Value)
                .Select(group => new EmailCount(
                    group.Key,
                    group.Count(),
                    group.Count(delivery => delivery.Status == EmailStatus.Sent),
                    group.Count(delivery => delivery.Status == EmailStatus.Pending),
                    group.Count(delivery => delivery.Status == EmailStatus.Failed)))
                .ToDictionaryAsync(count => count.RunId, cancellationToken);

    internal static MonitoringRunView View(MonitoringRun run) => new(
        run.Id,
        run.RunTrigger,
        run.Status,
        run.ScheduledFor,
        run.StartedAt,
        run.CompletedAt,
        run.SuppliersTotal,
        run.SuppliersNewFindings,
        run.SuppliersChanged,
        run.SuppliersUnchanged,
        run.SuppliersBaseline,
        run.SuppliersFailed,
        run.ErrorCode,
        ScheduleId: run.ScheduleId,
        ScheduleName: run.ScheduleName,
        Scope: run.ScopeLabel);

    private static SupplierChangeView View(SupplierChange change) => new(
        change.SupplierId,
        change.SupplierName,
        change.ChangeKind,
        change.ScreeningId,
        change.PreviousScreeningId,
        change.PreviousRiskLevel,
        change.RiskLevel,
        change.NewCount,
        change.ResolvedCount,
        change.SeverityIncreasedCount,
        change.Details is null ? [] : JsonSerializer.Deserialize<List<FindingChange>>(change.Details, WebhookEvents.Options) ?? [],
        change.ErrorCode);

    private sealed record EmailCount(Guid RunId, int Total, int Sent, int Pending, int Failed);

    private static DomainException NotFound(Guid id) => new(RadarErrors.MonitoringRunNotFound, $"Monitoring run {id} not found.");
}
