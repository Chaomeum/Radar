using Radar.Api.Domain.Screening;

namespace Radar.Api.Suppliers;

/// <summary>The summary of the latest screening of a supplier.</summary>
/// <param name="ScreeningId">Id of the screening: read it with <c>GET /api/v1/screenings/{id}</c>.</param>
/// <param name="Status">Status of the screening.</param>
/// <param name="RiskLevel">Highest severity of its findings; null while the screening has not completed.</param>
/// <param name="ScreenedAt">When the screening was requested.</param>
public sealed record SupplierLastResult(Guid ScreeningId, ScreeningStatus Status, RiskLevel? RiskLevel, DateTimeOffset ScreenedAt);
