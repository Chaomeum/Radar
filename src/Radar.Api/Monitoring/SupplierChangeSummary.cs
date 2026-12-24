using Radar.Api.Domain.Monitoring;
using Radar.Api.Domain.Screening;
using Radar.Contracts;

namespace Radar.Api.Monitoring;

/// <summary>A supplier whose findings changed, as it is told in a notification.</summary>
/// <param name="SupplierId">Id of the supplier.</param>
/// <param name="Name">Name of the supplier.</param>
/// <param name="Kind">NewFindings or Changed.</param>
/// <param name="PreviousRiskLevel">Highest severity before.</param>
/// <param name="RiskLevel">Highest severity now.</param>
/// <param name="NewCount">Findings that appeared.</param>
/// <param name="ResolvedCount">Findings that disappeared.</param>
/// <param name="SeverityIncreasedCount">Findings whose severity went up.</param>
/// <param name="ScreeningId">Screening of the run.</param>
public sealed record SupplierChangeSummary(
    Guid SupplierId,
    string Name,
    SupplierChangeKind Kind,
    RiskLevel? PreviousRiskLevel,
    RiskLevel? RiskLevel,
    int NewCount,
    int ResolvedCount,
    int SeverityIncreasedCount,
    Guid? ScreeningId);
