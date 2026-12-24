using Radar.Api.Domain.Monitoring;
using Radar.Api.Domain.Screening;
using Radar.Contracts;

namespace Radar.Api.Monitoring;

/// <summary>What changed for a supplier in a monitoring run.</summary>
/// <param name="SupplierId">Id of the supplier.</param>
/// <param name="SupplierName">Name of the supplier when the run started.</param>
/// <param name="Kind">Pending, Baseline, NewFindings, Changed, Unchanged or Failed.</param>
/// <param name="ScreeningId">Screening of the run; null if it could not be requested.</param>
/// <param name="PreviousScreeningId">Screening it was compared with; null for a baseline.</param>
/// <param name="PreviousRiskLevel">Highest severity before.</param>
/// <param name="RiskLevel">Highest severity now.</param>
/// <param name="NewCount">Findings that appeared.</param>
/// <param name="ResolvedCount">Findings that disappeared.</param>
/// <param name="SeverityIncreasedCount">Findings whose severity went up.</param>
/// <param name="Findings">The findings that changed.</param>
/// <param name="ErrorCode">Why it failed, if it did.</param>
public sealed record SupplierChangeView(
    Guid SupplierId,
    string SupplierName,
    SupplierChangeKind Kind,
    Guid? ScreeningId,
    Guid? PreviousScreeningId,
    RiskLevel? PreviousRiskLevel,
    RiskLevel? RiskLevel,
    int NewCount,
    int ResolvedCount,
    int SeverityIncreasedCount,
    IReadOnlyList<FindingChange> Findings,
    string? ErrorCode);
