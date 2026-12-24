using System.Data;
using FvIntegrityAi.Chassis.Errors;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Radar.Api.Domain.Monitoring;
using Radar.Api.Domain.Screening;
using Radar.Api.Domain.Suppliers;
using Radar.Api.Infrastructure.Persistence;
using Radar.Api.Suppliers;
using Radar.Api.Tenancy;

namespace Radar.Api.Monitoring;

/// <summary>
/// Starts monitoring runs in two steps. <b>Claim</b> is one short transaction that creates the <see cref="MonitoringRun"/> and moves the next
/// run of the client: it is what makes two instances start a run only once. <b>Launch</b> registers the suppliers of the run and creates
/// their screenings through <see cref="SupplierScreeningService"/> (the caps, the sources and the idempotency of any other bulk screening);
/// it can be repeated for a run that stayed in Starting, since the screenings it already created are found again by their idempotency keys.
/// With <see cref="MonitoringOptions.PacedRelease"/> the launch only creates the first block, up to the quota of open screenings of the
/// client, and <see cref="ReleaseNextAsync"/> releases the next ones as they end.
/// </summary>
public sealed partial class MonitoringRunStarter(
    RadarDbContext db,
    RequestContext context,
    SupplierScreeningService screening,
    IOptions<MonitoringOptions> options,
    IOptions<SupplierOptions> supplierOptions,
    TimeProvider clock,
    ILogger<MonitoringRunStarter> logger)
{
    private const int MaxMissedWindowsPerClaim = 400;

    /// <summary>Claims the run that is due for the schedule, if it still is and no other instance claimed it.</summary>
    /// <param name="tenantId">Tenant of the schedule.</param>
    /// <param name="scheduleId">Schedule that is due.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The id of the run, or null when there is nothing to start.</returns>
    public async Task<Guid?> ClaimScheduledAsync(Guid tenantId, Guid scheduleId, CancellationToken cancellationToken)
    {
        db.ChangeTracker.Clear();
        var strategy = db.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(
            async ct =>
            {
                db.ChangeTracker.Clear();
                var now = clock.GetUtcNow();
                await using var transaction = await db.Database.BeginTransactionAsync(ct);
                var settings = await db.MonitoringPlans
                    .FromSql($"SELECT * FROM radar.monitoring_schedules WITH (UPDLOCK, READPAST, ROWLOCK) WHERE id = {scheduleId} AND tenant_id = {tenantId} AND deleted_at IS NULL")
                    .IgnoreQueryFilters()
                    .SingleOrDefaultAsync(ct);
                if (settings is not { IsEnabled: true, NextRunAt: { } dueAt } || dueAt > now)
                {
                    return null;
                }

                // A run still open (for example one started by hand) delays this one instead of overlapping it.
                if (await db.MonitoringRuns.IgnoreQueryFilters().AnyAsync(run => run.TenantId == tenantId && (run.Status == MonitoringRunStatus.Starting || run.Status == MonitoringRunStatus.Running), ct))
                {
                    return null;
                }

                var run = new MonitoringRun
                {
                    Id = Guid.CreateVersion7(),
                    TenantId = tenantId,
                    ApplicationId = settings.ApplicationId,
                    WindowKey = MonitoringWindow.Scheduled(dueAt, scheduleId),
                    ScheduleId = scheduleId,
                    ScheduleName = settings.Name,
                    ScopeLabel = MonitoringScope.Of(settings).Describe(),
                    ScheduleFrequency = settings.Frequency,
                    ScheduleScopeAll = settings.ScopeAll,
                    ScheduleScopeFilter = settings.ScopeFilter,
                    RunTrigger = MonitoringTrigger.Scheduled,
                    Status = MonitoringRunStatus.Starting,
                    ScheduledFor = dueAt,
                    StartedAt = now,
                };
                db.MonitoringRuns.Add(run);
                var zone = TimeZoneInfo.FindSystemTimeZoneById(settings.TimeZone);
                MonitoringSchedule.TryParseTime(settings.TimeOfDay, out var timeOfDay);
                settings.NextRunAt = MonitoringSchedule.NextAfterRun(settings.Frequency, zone, timeOfDay, (DayOfWeek)settings.DayOfWeek, settings.DayOfMonth, dueAt, now);
                settings.LastRunAt = now;
                db.MonitoringWindows.Add(NewWindow(tenantId, scheduleId, dueAt, settings.Frequency, MonitoringWindowStatus.Executed, run.Id, now));
                // shortcut: windows beyond the cap are not recorded; a schedule this late has bigger problems, raise the cap if dashboards need them.
                foreach (var missed in MonitoringSchedule.MissedWindows(settings.Frequency, zone, timeOfDay, (DayOfWeek)settings.DayOfWeek, settings.DayOfMonth, dueAt, settings.NextRunAt.Value, MaxMissedWindowsPerClaim))
                {
                    db.MonitoringWindows.Add(NewWindow(tenantId, scheduleId, missed, settings.Frequency, MonitoringWindowStatus.Missed, null, now));
                }

                try
                {
                    await db.SaveChangesAsync(ct);
                }
                catch (DbUpdateException)
                {
                    // The same window was claimed by another instance (unique tenant and window).
                    return null;
                }

                await transaction.CommitAsync(ct);
                return (Guid?)run.Id;
            },
            cancellationToken);
    }

    private static MonitoringWindowRecord NewWindow(Guid tenantId, Guid scheduleId, DateTimeOffset dueAt, MonitoringFrequency frequency, MonitoringWindowStatus status, Guid? runId, DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(),
        TenantId = tenantId,
        ScheduleId = scheduleId,
        DueAt = dueAt,
        Frequency = frequency,
        Status = status,
        MonitoringRunId = runId,
        CreatedAt = now,
    };

    /// <summary>Claims a run on behalf of the client. Only one run can be open, and runs by hand keep a pause between them (per schedule).</summary>
    /// <param name="scheduleId">The schedule to review now; null for the whole portfolio.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The id of the new run.</returns>
    public async Task<Guid> ClaimManualAsync(Guid? scheduleId, CancellationToken cancellationToken)
    {
        var tenantId = context.RequiredTenantId;
        var strategy = db.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(
            async ct =>
            {
                db.ChangeTracker.Clear();
                var now = clock.GetUtcNow();
                await using var transaction = await db.Database.BeginTransactionAsync(ct);
                var key = $"radar.monitoring.{tenantId:N}";
                await db.Database.ExecuteSqlInterpolatedAsync($"EXEC sp_getapplock @Resource = {key}, @LockMode = N'Exclusive', @LockOwner = N'Transaction', @LockTimeout = 10000", ct);
                if (await db.MonitoringRuns.AnyAsync(run => run.Status == MonitoringRunStatus.Starting || run.Status == MonitoringRunStatus.Running, ct))
                {
                    throw new DomainException(RadarErrors.MonitoringRunInProgress, "A monitoring run of this client is still in progress.");
                }

                MonitoringPlan? plan = null;
                if (scheduleId is { } planId)
                {
                    plan = await db.MonitoringPlans.SingleOrDefaultAsync(candidate => candidate.Id == planId, ct)
                        ?? throw new DomainException(RadarErrors.ScheduleNotFound, $"Monitoring schedule {planId} not found.");
                }

                var since = now.AddMinutes(-Math.Max(0, options.Value.ManualRunCooldownMinutes));
                if (await db.MonitoringRuns.AnyAsync(run => run.RunTrigger == MonitoringTrigger.Manual && run.ScheduleId == scheduleId && run.StartedAt > since, ct))
                {
                    throw new DomainException(RadarErrors.MonitoringRunTooSoon, $"A run can be started by hand once every {options.Value.ManualRunCooldownMinutes} minutes.");
                }

                var id = Guid.CreateVersion7();
                db.MonitoringRuns.Add(new MonitoringRun
                {
                    Id = id,
                    TenantId = tenantId,
                    ApplicationId = context.RequiredApplicationId,
                    WindowKey = MonitoringWindow.Manual(id),
                    ScheduleId = plan?.Id,
                    ScheduleName = plan?.Name,
                    ScopeLabel = (plan is null ? MonitoringScope.Everything : MonitoringScope.Of(plan)).Describe(),
                    ScheduleFrequency = plan?.Frequency,
                    ScheduleScopeAll = plan?.ScopeAll,
                    ScheduleScopeFilter = plan?.ScopeFilter,
                    RunTrigger = MonitoringTrigger.Manual,
                    Status = MonitoringRunStatus.Starting,
                    StartedAt = now,
                });
                if (plan is not null)
                {
                    plan.LastRunAt = now;
                }

                await db.SaveChangesAsync(ct);
                await transaction.CommitAsync(ct);
                return id;
            },
            cancellationToken);
    }

    /// <summary>
    /// Writes the supplier changes of the run (one per active supplier, with the screening to compare with) and creates the screenings, or
    /// only the first block of them with <see cref="MonitoringOptions.PacedRelease"/>.
    /// The request context must be set to the tenant and application of the run.
    /// </summary>
    /// <param name="runId">The run in Starting.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    public async Task LaunchAsync(Guid runId, CancellationToken cancellationToken)
    {
        db.ChangeTracker.Clear();
        var run = await db.MonitoringRuns.AsNoTracking().SingleOrDefaultAsync(candidate => candidate.Id == runId, cancellationToken);
        if (run is not { Status: MonitoringRunStatus.Starting })
        {
            return;
        }

        var now = clock.GetUtcNow();
        var existing = await db.SupplierChanges.Where(change => change.MonitoringRunId == runId).Select(change => change.SupplierId).ToListAsync(cancellationToken);
        var limit = Math.Max(1, options.Value.MaxSuppliersPerRun) - existing.Count;
        if (limit > 0)
        {
            var scope = MonitoringScope.Everything;
            if (run.ScheduleId is { } planId && await db.MonitoringPlans.AsNoTracking().SingleOrDefaultAsync(candidate => candidate.Id == planId, cancellationToken) is { } plan)
            {
                scope = MonitoringScope.Of(plan);
            }

            var candidates = scope.Apply(db.Suppliers.AsNoTracking().Where(supplier => supplier.Status == SupplierStatus.Active && !existing.Contains(supplier.Id)));
            // A retry of a launch that did not finish recomputes the exclusions, so none is left for a supplier that is screened now.
            await db.MonitoringRunExclusions.Where(exclusion => exclusion.MonitoringRunId == runId).ExecuteDeleteAsync(cancellationToken);
            if (run.RunTrigger == MonitoringTrigger.Scheduled)
            {
                // Overlapping schedules: what another run of the client already reviewed a moment ago is not screened again.
                var since = run.StartedAt.AddMinutes(-Math.Max(0, options.Value.DedupeWindowMinutes));
                var recentChanges = db.SupplierChanges.Where(change => change.MonitoringRunId != runId && change.CreatedAt >= since && change.ChangeKind != SupplierChangeKind.Failed);
                var recent = recentChanges.Select(change => change.SupplierId);
                // shortcut: ids of the covered suppliers are loaded (32 bytes each, at most the active suppliers of the scope); upgrade to INSERT..SELECT if scopes reach millions.
                var covered = await candidates
                    .Where(supplier => recent.Contains(supplier.Id))
                    .Select(supplier => new
                    {
                        SupplierId = supplier.Id,
                        RunId = recentChanges.Where(change => change.SupplierId == supplier.Id).OrderBy(change => change.CreatedAt).ThenBy(change => change.MonitoringRunId).Select(change => change.MonitoringRunId).First(),
                    })
                    .ToListAsync(cancellationToken);
                foreach (var item in covered)
                {
                    db.MonitoringRunExclusions.Add(NewExclusion(run, item.SupplierId, MonitoringExclusionReason.Covered, item.RunId, now));
                }

                candidates = candidates.Where(supplier => !recent.Contains(supplier.Id));
            }

            var ordered = candidates.OrderBy(supplier => supplier.NormalizedName);
            var suppliers = await ordered.Take(limit).ToListAsync(cancellationToken);
            // shortcut: same bound as above, only ids of the suppliers beyond the limit.
            var overLimit = await ordered.Skip(limit).Select(supplier => supplier.Id).ToListAsync(cancellationToken);
            foreach (var supplierId in overLimit)
            {
                db.MonitoringRunExclusions.Add(NewExclusion(run, supplierId, MonitoringExclusionReason.OverLimit, null, now));
            }

            foreach (var supplier in suppliers)
            {
                var hasPrevious = supplier.LastScreeningId is not null && supplier.LastScreeningStatus is ScreeningStatus.Completed or ScreeningStatus.CompletedWithErrors;
                db.SupplierChanges.Add(new SupplierChange
                {
                    Id = Guid.CreateVersion7(),
                    TenantId = run.TenantId,
                    MonitoringRunId = runId,
                    SupplierId = supplier.Id,
                    SupplierName = supplier.Name.Length > 300 ? supplier.Name[..300] : supplier.Name,
                    PreviousScreeningId = hasPrevious ? supplier.LastScreeningId : null,
                    PreviousRiskLevel = hasPrevious ? supplier.LastRiskLevel : null,
                    ChangeKind = SupplierChangeKind.Pending,
                    CreatedAt = now,
                });
            }

            await db.SaveChangesAsync(cancellationToken);
        }

        await ReleaseAsync(run, cancellationToken);

        db.ChangeTracker.Clear();
        var total = await db.SupplierChanges.CountAsync(change => change.MonitoringRunId == runId, cancellationToken);
        await db.MonitoringRuns.Where(candidate => candidate.Id == runId && candidate.Status == MonitoringRunStatus.Starting)
            .ExecuteUpdateAsync(set => set.SetProperty(candidate => candidate.Status, MonitoringRunStatus.Running).SetProperty(candidate => candidate.SuppliersTotal, total), cancellationToken);
        LogLaunched(runId, total);
    }

    /// <summary>
    /// Creates the screenings of the next block of a running run whose suppliers are not all released yet (see
    /// <see cref="MonitoringOptions.PacedRelease"/>). The request context must be set to the tenant and application of the run.
    /// </summary>
    /// <param name="runId">The run in Running.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>How many suppliers were released.</returns>
    public async Task<int> ReleaseNextAsync(Guid runId, CancellationToken cancellationToken)
    {
        db.ChangeTracker.Clear();
        var run = await db.MonitoringRuns.AsNoTracking().SingleOrDefaultAsync(candidate => candidate.Id == runId, cancellationToken);
        return run is { Status: MonitoringRunStatus.Running } ? await ReleaseAsync(run, cancellationToken) : 0;
    }

    // Without paced release every supplier not released yet is screened now (also what a paced run has left if the option is turned off).
    private async Task<int> ReleaseAsync(MonitoringRun run, CancellationToken cancellationToken)
    {
        if (!options.Value.PacedRelease)
        {
            var all = await UnreleasedAsync(run.Id, int.MaxValue, cancellationToken);
            await ScreenAsync(run, all, cancellationToken);
            return all.Count;
        }

        // A session lock on a connection kept open, because the screenings are created in transactions of their own. It does not wait:
        // the instance that does not get it leaves the block to the one that has it, so two instances never both see the same free slots.
        await db.Database.OpenConnectionAsync(cancellationToken);
        try
        {
            var resource = $"radar.monitoring.release.{run.TenantId:N}";
            if (!await TryLockAsync(resource, cancellationToken))
            {
                return 0;
            }

            try
            {
                var free = Math.Max(1, options.Value.MaxOpenScreeningsPerTenant) - await OpenScreeningsAsync(run.TenantId, cancellationToken);
                if (free <= 0)
                {
                    return 0;
                }

                var block = await UnreleasedAsync(run.Id, free, cancellationToken);
                await ScreenAsync(run, block, cancellationToken);
                if (block.Count > 0)
                {
                    LogReleased(run.Id, block.Count);
                }

                return block.Count;
            }
            finally
            {
                await db.Database.ExecuteSqlInterpolatedAsync($"EXEC sys.sp_releaseapplock @Resource = {resource}, @LockOwner = N'Session'", CancellationToken.None);
            }
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }

    private async Task<bool> TryLockAsync(string resource, CancellationToken cancellationToken)
    {
        var result = new SqlParameter("@result", SqlDbType.Int) { Direction = ParameterDirection.Output };
        await db.Database.ExecuteSqlRawAsync(
            "EXEC @result = sys.sp_getapplock @Resource = @resource, @LockMode = N'Exclusive', @LockOwner = N'Session', @LockTimeout = 0;",
            [result, new SqlParameter("@resource", resource)],
            cancellationToken);
        return result.Value is int status && status >= 0;
    }

    // The monitoring screenings of the client that are still pending or running, in all its open runs.
    private Task<int> OpenScreeningsAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        var openRuns = db.MonitoringRuns.Where(run => run.TenantId == tenantId && (run.Status == MonitoringRunStatus.Starting || run.Status == MonitoringRunStatus.Running)).Select(run => run.Id);
        return db.SupplierChanges
            .Where(change => openRuns.Contains(change.MonitoringRunId) && change.ChangeKind == SupplierChangeKind.Pending && change.ScreeningId != null)
            .Join(db.ScreeningRequests, change => change.ScreeningId, screening => (Guid?)screening.Id, (_, screening) => screening.Status)
            .CountAsync(status => status == ScreeningStatus.Pending || status == ScreeningStatus.Running, cancellationToken);
    }

    // Registered suppliers whose screening is not created yet, by name so the blocks follow the order of the portfolio.
    private Task<List<Guid>> UnreleasedAsync(Guid runId, int count, CancellationToken cancellationToken) =>
        db.SupplierChanges.AsNoTracking()
            .Where(change => change.MonitoringRunId == runId && change.ScreeningId == null && change.ChangeKind == SupplierChangeKind.Pending)
            .OrderBy(change => change.SupplierName)
            .ThenBy(change => change.Id)
            .Select(change => change.SupplierId)
            .Take(count)
            .ToListAsync(cancellationToken);

    private async Task ScreenAsync(MonitoringRun run, List<Guid> supplierIds, CancellationToken cancellationToken)
    {
        var chunkSize = Math.Max(1, supplierOptions.Value.MaxScreeningsPerRequest);
        var key = MonitoringWindow.IdempotencyKey(run.WindowKey);
        foreach (var chunk in supplierIds.Chunk(chunkSize))
        {
            await ScreenChunkAsync(run.Id, chunk, key, run.RunTrigger == MonitoringTrigger.Scheduled ? ScreeningOrigin.Automatic : ScreeningOrigin.Manual, cancellationToken);
        }
    }

    private static MonitoringRunExclusion NewExclusion(MonitoringRun run, Guid supplierId, MonitoringExclusionReason reason, Guid? coveredByRunId, DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(),
        TenantId = run.TenantId,
        MonitoringRunId = run.Id,
        SupplierId = supplierId,
        Reason = reason,
        CoveredByRunId = coveredByRunId,
        CreatedAt = now,
    };

    private async Task ScreenChunkAsync(Guid runId, Guid[] supplierIds, string key, ScreeningOrigin origin, CancellationToken cancellationToken)
    {
        ScreenSuppliersResponse? response = null;
        string? failure = null;
        try
        {
            response = await screening.ScreenAsync(new ScreenSuppliersRequest { SupplierIds = supplierIds, Refresh = true }, key, cancellationToken, origin);
        }
        catch (DomainException exception)
        {
            failure = exception.Error.Code;
        }

        db.ChangeTracker.Clear();
        var changes = await db.SupplierChanges.Where(change => change.MonitoringRunId == runId && supplierIds.Contains(change.SupplierId)).ToListAsync(cancellationToken);
        var links = response?.Screenings.ToDictionary(link => link.SupplierId) ?? [];
        var failures = response?.Failed.ToDictionary(item => item.SupplierId) ?? [];
        foreach (var change in changes)
        {
            if (links.TryGetValue(change.SupplierId, out var link))
            {
                change.ScreeningId = link.ScreeningId;
            }
            else
            {
                change.ChangeKind = SupplierChangeKind.Failed;
                change.ErrorCode = failure ?? (failures.TryGetValue(change.SupplierId, out var item) ? item.Code : "SUPPLIER_SKIPPED");
            }
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Monitoring run {RunId} launched with {Suppliers} supplier(s)")]
    private partial void LogLaunched(Guid runId, int suppliers);

    [LoggerMessage(Level = LogLevel.Information, Message = "Monitoring run {RunId} released {Suppliers} more supplier(s)")]
    private partial void LogReleased(Guid runId, int suppliers);
}
