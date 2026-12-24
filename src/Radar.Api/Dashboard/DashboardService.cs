using Microsoft.EntityFrameworkCore;
using Radar.Api.Domain.Screening;
using Radar.Api.Domain.Suppliers;
using Radar.Api.Infrastructure.Persistence;
using Radar.Api.Monitoring;

namespace Radar.Api.Dashboard;

/// <summary>Builds the home of a client from its own data; every query is filtered by the tenant of the request.</summary>
public sealed class DashboardService(RadarDbContext db)
{
    private const int RecentCount = 5;

    /// <summary>Returns the summary of the current tenant.</summary>
    /// <param name="cancellationToken">Cancels the operation.</param>
    public async Task<DashboardView> GetAsync(CancellationToken cancellationToken)
    {
        var active = db.Suppliers.AsNoTracking().Where(supplier => supplier.Status == SupplierStatus.Active);
        var byRisk = await active
            .GroupBy(supplier => supplier.LastRiskLevel)
            .Select(group => new { Risk = group.Key, Count = group.Count() })
            .ToListAsync(cancellationToken);
        int Of(RiskLevel? risk) => byRisk.Where(row => row.Risk == risk).Sum(row => row.Count);

        var enabledPlans = db.MonitoringPlans.AsNoTracking().Where(plan => plan.IsEnabled);
        var monitoringEnabled = await enabledPlans.AnyAsync(cancellationToken);
        var nextRun = await enabledPlans.MinAsync(plan => plan.NextRunAt, cancellationToken);
        var lastRun = await db.MonitoringRuns.AsNoTracking().OrderByDescending(run => run.StartedAt).FirstOrDefaultAsync(cancellationToken);
        var unread = await db.Notifications.CountAsync(notification => notification.ReadAt == null && notification.ArchivedAt == null, cancellationToken);
        var recent = await active
            .Where(supplier => supplier.LastRiskLevel != null && supplier.LastRiskLevel != RiskLevel.None)
            .OrderByDescending(supplier => supplier.LastScreenedAt)
            .Take(RecentCount)
            .Select(supplier => new DashboardFindingView(supplier.Id, supplier.Name, supplier.Country, supplier.LastRiskLevel!.Value, supplier.LastScreeningId, supplier.LastScreenedAt))
            .ToListAsync(cancellationToken);

        return new DashboardView(
            byRisk.Sum(row => row.Count),
            Of(null),
            Of(RiskLevel.None),
            Of(RiskLevel.Low),
            Of(RiskLevel.Medium),
            Of(RiskLevel.High),
            monitoringEnabled,
            monitoringEnabled ? nextRun : null,
            lastRun is null ? null : MonitoringService.View(lastRun),
            unread,
            recent);
    }
}
