using Radar.Api.Domain.Screening;

namespace Radar.Api.Reports;

/// <summary>What changed against the previous completed search of the same third party (periodic searches only).</summary>
public sealed record ReportComparison(
    DateTimeOffset PreviousRequestedAt,
    RiskLevel PreviousRiskLevel,
    RiskLevel RiskLevel,
    int PreviousMatches,
    int Matches,
    IReadOnlyList<ReportFinding> NewFindings,
    int ResolvedFindings);
