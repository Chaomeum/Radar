using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Radar.Api.Domain.Monitoring;
using Radar.Api.Infrastructure.Persistence;
using Radar.Api.Tenancy;

namespace Radar.Api.Monitoring;

/// <summary>
/// Starts the monitoring runs that are due, resumes those that stayed half started, releases the next block of the paced runs
/// (<see cref="MonitoringOptions.PacedRelease"/>) and closes those whose screenings ended. With
/// <see cref="MonitoringOptions.LaunchInBackground"/> it also launches the runs started by hand, woken by <see cref="MonitoringLaunchSignal"/>. It is safe to
/// run in several instances: a run is claimed in a transaction that locks the schedule with <c>READPAST</c> and has a unique
/// window, a block is released under a lock of the client, and a run is closed under a lock of the run (see <see cref="MonitoringRunStarter"/> and
/// <see cref="MonitoringRunFinalizer"/>).
/// </summary>
public sealed partial class MonitoringScheduler(IServiceScopeFactory scopes, IOptions<MonitoringOptions> options, MonitoringLaunchSignal signal, TimeProvider clock, ILogger<MonitoringScheduler> logger) : BackgroundService
{
    private const int MaxDuePerRound = 20;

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
        LogStarted(settings.IntervalSeconds);
        Task<bool>? tick = null;
        while (true)
        {
            var wake = signal.NextAsync();
            try
            {
                await RunOnceAsync(stoppingToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                LogRoundFailed(exception);
            }

            // The pending tick is kept across wake-ups: a PeriodicTimer allows only one wait at a time.
            tick ??= timer.WaitForNextTickAsync(stoppingToken).AsTask();
            if (await Task.WhenAny(tick, wake) == tick)
            {
                if (!await tick)
                {
                    return;
                }

                tick = null;
            }
        }
    }

    /// <summary>One round: launches the due runs, resumes the half started ones (and those started by hand in the background), releases the next block of the paced ones and closes the finished ones.</summary>
    internal async Task<MonitoringRound> RunOnceAsync(CancellationToken cancellationToken)
    {
        var started = 0;
        foreach (var (tenantId, scheduleId) in await DuePlansAsync(cancellationToken))
        {
            try
            {
                started += await StartAsync(tenantId, scheduleId, cancellationToken) ? 1 : 0;
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                LogRunFailed(tenantId, exception);
            }
        }

        var resumed = 0;
        foreach (var run in await StartingRunsAsync(cancellationToken))
        {
            try
            {
                await LaunchAsync(run.Id, run.TenantId, run.ApplicationId, cancellationToken);
                resumed++;
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                LogRunFailed(run.TenantId, exception);
            }
        }

        var released = await ReleaseAsync(cancellationToken);
        var completed = await FinalizeAsync(cancellationToken);
        return new MonitoringRound(started, resumed, completed, released);
    }

    // The runs that still have suppliers to release; each releases its next block if its client has free slots.
    private async Task<int> ReleaseAsync(CancellationToken cancellationToken)
    {
        List<(Guid Id, Guid TenantId, Guid ApplicationId)> runs;
        await using (var scope = scopes.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<RadarDbContext>();
            var pending = db.SupplierChanges.IgnoreQueryFilters().Where(change => change.ScreeningId == null && change.ChangeKind == SupplierChangeKind.Pending);
            var rows = await db.MonitoringRuns.IgnoreQueryFilters().AsNoTracking()
                .Where(run => run.Status == MonitoringRunStatus.Running && pending.Any(change => change.MonitoringRunId == run.Id))
                .OrderBy(run => run.StartedAt)
                .Select(run => new { run.Id, run.TenantId, run.ApplicationId })
                .Take(MaxDuePerRound)
                .ToListAsync(cancellationToken);
            runs = [.. rows.Select(run => (run.Id, run.TenantId, run.ApplicationId))];
        }

        var released = 0;
        foreach (var run in runs)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var starter = await StarterForAsync(scope.ServiceProvider, run.TenantId, run.ApplicationId, cancellationToken);
                released += await starter.ReleaseNextAsync(run.Id, cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                LogReleaseFailed(run.Id, exception);
            }
        }

        return released;
    }

    // A tenant runs one review at a time, so only its most overdue schedule is tried per round; the others follow in the next ones.
    private async Task<List<(Guid TenantId, Guid ScheduleId)>> DuePlansAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<RadarDbContext>();
        var now = clock.GetUtcNow();
        var due = await db.MonitoringPlans.IgnoreQueryFilters().AsNoTracking()
            .Where(plan => plan.IsEnabled && plan.NextRunAt != null && plan.NextRunAt <= now && plan.DeletedAt == null)
            .OrderBy(plan => plan.NextRunAt)
            .Select(plan => new { plan.TenantId, plan.Id })
            .Take(MaxDuePerRound * 10)
            .ToListAsync(cancellationToken);
        return [.. due.GroupBy(plan => plan.TenantId).Select(group => (group.Key, group.First().Id)).Take(MaxDuePerRound)];
    }

    private async Task<List<(Guid Id, Guid TenantId, Guid ApplicationId)>> StartingRunsAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<RadarDbContext>();
        var now = clock.GetUtcNow();
        var cutoff = now.AddMinutes(-Math.Max(1, options.Value.StartingStaleMinutes));
        var abandoned = now.AddMinutes(-Math.Max(1, options.Value.RunTimeoutMinutes));
        var background = options.Value.LaunchInBackground;
        await db.MonitoringRuns.IgnoreQueryFilters()
            .Where(run => run.Status == MonitoringRunStatus.Starting && run.StartedAt < abandoned)
            .ExecuteUpdateAsync(
                set => set.SetProperty(run => run.Status, MonitoringRunStatus.Failed)
                    .SetProperty(run => run.CompletedAt, now)
                    .SetProperty(run => run.ErrorCode, "MONITORING_START_TIMEOUT"),
                cancellationToken);
        var runs = await db.MonitoringRuns.IgnoreQueryFilters().AsNoTracking()
            // Runs started by hand in the background are launched at once. Two instances may both pick one: that is safe, because supplier
            // changes are unique per run and supplier and the screenings converge on the idempotency key of the run.
            .Where(run => run.Status == MonitoringRunStatus.Starting && (run.StartedAt < cutoff || (background && run.RunTrigger == MonitoringTrigger.Manual)))
            .OrderBy(run => run.StartedAt)
            .Select(run => new { run.Id, run.TenantId, run.ApplicationId })
            .Take(MaxDuePerRound)
            .ToListAsync(cancellationToken);
        return [.. runs.Select(run => (run.Id, run.TenantId, run.ApplicationId))];
    }

    private async Task<bool> StartAsync(Guid tenantId, Guid scheduleId, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var starter = scope.ServiceProvider.GetRequiredService<MonitoringRunStarter>();
        if (await starter.ClaimScheduledAsync(tenantId, scheduleId, cancellationToken) is not { } runId)
        {
            return false;
        }

        var db = scope.ServiceProvider.GetRequiredService<RadarDbContext>();
        var applicationId = await db.MonitoringRuns.IgnoreQueryFilters().AsNoTracking().Where(run => run.Id == runId).Select(run => run.ApplicationId).SingleAsync(cancellationToken);
        await LaunchInScopeAsync(scope.ServiceProvider, runId, tenantId, applicationId, cancellationToken);
        return true;
    }

    private async Task LaunchAsync(Guid runId, Guid tenantId, Guid applicationId, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        await LaunchInScopeAsync(scope.ServiceProvider, runId, tenantId, applicationId, cancellationToken);
    }

    private static async Task LaunchInScopeAsync(IServiceProvider services, Guid runId, Guid tenantId, Guid applicationId, CancellationToken cancellationToken)
    {
        var starter = await StarterForAsync(services, tenantId, applicationId, cancellationToken);
        await starter.LaunchAsync(runId, cancellationToken);
    }

    private static async Task<MonitoringRunStarter> StarterForAsync(IServiceProvider services, Guid tenantId, Guid applicationId, CancellationToken cancellationToken)
    {
        var db = services.GetRequiredService<RadarDbContext>();
        var tenantCode = await db.Tenants.AsNoTracking().Where(tenant => tenant.Id == tenantId).Select(tenant => tenant.Code).SingleAsync(cancellationToken);
        var applicationCode = await db.Applications.AsNoTracking().Where(app => app.Id == applicationId).Select(app => app.Code).SingleAsync(cancellationToken);
        var context = services.GetRequiredService<RequestContext>();
        context.SetApplication(applicationId, applicationCode, canManageTenants: false);
        context.SetTenant(tenantId, tenantCode);
        return services.GetRequiredService<MonitoringRunStarter>();
    }

    private async Task<int> FinalizeAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var finalizer = scope.ServiceProvider.GetRequiredService<MonitoringRunFinalizer>();
        var completed = 0;
        foreach (var runId in await finalizer.OpenRunsAsync(cancellationToken))
        {
            try
            {
                completed += await finalizer.TryFinalizeAsync(runId, cancellationToken) ? 1 : 0;
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                LogFinalizeFailed(runId, exception);
            }
        }

        return completed;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Monitoring scheduler started: it looks for due runs every {IntervalSeconds} seconds")]
    private partial void LogStarted(int intervalSeconds);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The monitoring scheduler is disabled (Radar:Monitoring:Enabled = false): this instance starts no runs")]
    private partial void LogDisabled();

    [LoggerMessage(Level = LogLevel.Error, Message = "Monitoring run of tenant {TenantId} failed to start; it is retried")]
    private partial void LogRunFailed(Guid tenantId, Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "Monitoring run {RunId} could not be closed; it is retried")]
    private partial void LogFinalizeFailed(Guid runId, Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "The next block of monitoring run {RunId} could not be released; it is retried")]
    private partial void LogReleaseFailed(Guid runId, Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "The monitoring round failed; it is retried in the next round")]
    private partial void LogRoundFailed(Exception exception);
}
