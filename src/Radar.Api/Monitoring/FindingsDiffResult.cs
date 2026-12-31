using Radar.Api.Domain.Monitoring;

namespace Radar.Api.Monitoring;

/// <summary>The difference between two screenings of a supplier.</summary>
/// <param name="Kind">New findings, changed, or unchanged (never baseline or failed: the caller decides those).</param>
/// <param name="Changes">The findings that changed, newest first by kind: new, severity increased, resolved.</param>
/// <param name="NewCount">Findings that appeared.</param>
/// <param name="ResolvedCount">Findings that disappeared.</param>
/// <param name="SeverityIncreasedCount">Findings that stayed and became more severe.</param>
public sealed record FindingsDiffResult(SupplierChangeKind Kind, IReadOnlyList<FindingChange> Changes, int NewCount, int ResolvedCount, int SeverityIncreasedCount)
{
    internal bool MissingUnverifiedCandidate { get; init; }
    internal bool IncompatibleCoverage { get; init; }
}
