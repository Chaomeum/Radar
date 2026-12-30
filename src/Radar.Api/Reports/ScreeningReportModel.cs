using Radar.Api.Domain.Screening;
using Radar.Api.Screening;
using Radar.Contracts;

namespace Radar.Api.Reports;

/// <summary>Everything the PDF report of a screening shows, free of layout.</summary>
public sealed record ScreeningReportModel(
    Guid ScreeningId,
    string SubjectName,
    SubjectType SubjectType,
    string? Country,
    string? DocumentType,
    string? DocumentNumber,
    string? RequestedBy,
    DateTimeOffset RequestedAt,
    DateTimeOffset? CompletedAt,
    ScreeningOrigin Origin,
    ScreeningStatus Status,
    RiskLevel RiskLevel,
    int TotalMatches,
    DateTimeOffset GeneratedAt,
    IReadOnlyList<ReportSourceSection> Sources,
    IReadOnlyList<ReportFinding> RelevantFindings,
    ReportComparison? Comparison,
    string? Scope,
    ScreeningCoverage Coverage,
    IReadOnlyList<NotApplicableSource> Exclusions)
{
    public bool IncompatibleComparison { get; init; }

    public bool RequiresReview => Coverage.Reconciled == false || Status != ScreeningStatus.Completed || Sources.Count == 0 ||
        Sources.Any(source => source.ReviewNote is not null || source.Status != SearchStatus.Completed);
}
