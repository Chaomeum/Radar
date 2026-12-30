using Radar.Api.Domain.Screening;

namespace Radar.Api.Reports;

/// <summary>What one source answered, with its findings: one section of the detail pages.</summary>
public sealed record ReportSourceSection(
    string Code,
    string Name,
    string Category,
    SearchStatus Status,
    int MatchCount,
    string? ErrorMessage,
    IReadOnlyList<ReportFinding> Findings,
    string? ReviewNote = null,
    bool FromCache = false,
    DateTimeOffset? RetrievedAt = null,
    string? ErrorCode = null);
