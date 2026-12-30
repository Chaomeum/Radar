using System.Text.Json;
using Radar.Api.Domain.Screening;
using Radar.Contracts;

namespace Radar.Api.Screening;

/// <summary>Results of a screening, by subject and source.</summary>
public sealed record ScreeningResultsResponse(
    Guid ScreeningId,
    ScreeningStatus Status,
    string? ExternalReference,
    DateTimeOffset RequestedAt,
    DateTimeOffset? CompletedAt,
    IReadOnlyList<SubjectResultsView> Subjects,
    int? SelectedCount = null,
    IReadOnlyList<NotApplicableSource>? NotApplicable = null,
    string? Scope = null)
{
    internal string? PolicyKey { get; init; }

    public ScreeningCoverage Coverage => ScreeningCoverage.Count(SelectedCount, NotApplicable?.Count,
        Subjects.SelectMany(subject => subject.Sources).Select(s => (s.Status, s.FromCache, s.ErrorCode)));
}
