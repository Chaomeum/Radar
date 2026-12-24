using Radar.Api.Domain.Screening;

namespace Radar.Api.Dashboard;

/// <summary>A supplier of the client whose latest screening has findings.</summary>
/// <param name="SupplierId">Id of the supplier.</param>
/// <param name="Name">Name of the supplier.</param>
/// <param name="Country">ISO 3166-1 alpha-2 code of the supplier.</param>
/// <param name="RiskLevel">Highest severity of its findings.</param>
/// <param name="ScreeningId">Its latest screening.</param>
/// <param name="ScreenedAt">When that screening ended.</param>
public sealed record DashboardFindingView(
    Guid SupplierId,
    string Name,
    string Country,
    RiskLevel RiskLevel,
    Guid? ScreeningId,
    DateTimeOffset? ScreenedAt);
