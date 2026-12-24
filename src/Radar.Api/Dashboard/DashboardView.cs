using Radar.Api.Monitoring;

namespace Radar.Api.Dashboard;

/// <summary>What a client sees when it enters: its supplier portfolio, the last monitoring run, unread notifications and the suppliers with findings.</summary>
/// <param name="SuppliersActive">Suppliers in the portfolio (not archived).</param>
/// <param name="SuppliersNotScreened">Active suppliers with no completed screening yet.</param>
/// <param name="SuppliersClean">Active suppliers whose latest screening has no findings.</param>
/// <param name="SuppliersLowRisk">Active suppliers whose highest finding is Low.</param>
/// <param name="SuppliersMediumRisk">Active suppliers whose highest finding is Medium.</param>
/// <param name="SuppliersHighRisk">Active suppliers whose highest finding is High.</param>
/// <param name="MonitoringEnabled">Whether the periodic monitoring is on.</param>
/// <param name="NextRunAt">When the next scheduled run is due; null when the monitoring is off.</param>
/// <param name="LastRun">The latest monitoring run; null when there is none.</param>
/// <param name="UnreadNotifications">Notifications not read yet.</param>
/// <param name="RecentFindings">Suppliers with findings, the most recently screened first (at most 5).</param>
public sealed record DashboardView(
    int SuppliersActive,
    int SuppliersNotScreened,
    int SuppliersClean,
    int SuppliersLowRisk,
    int SuppliersMediumRisk,
    int SuppliersHighRisk,
    bool MonitoringEnabled,
    DateTimeOffset? NextRunAt,
    MonitoringRunView? LastRun,
    int UnreadNotifications,
    IReadOnlyList<DashboardFindingView> RecentFindings);
