using System.Text.Json;
using Radar.Api.Domain.Screening;
using Radar.Contracts;

namespace Radar.Api.Screening;

/// <summary>A screening and the state of each of its searches.</summary>
public sealed record ScreeningResponse(
    Guid Id,
    ScreeningStatus Status,
    string? ExternalReference,
    string Tenant,
    string Application,
    DateTimeOffset RequestedAt,
    DateTimeOffset? CompletedAt,
    SubjectView Subject,
    IReadOnlyList<SearchView> Searches,
    ScreeningLinks Links,
    string? RequestedBy = null,
    ScreeningOrigin Origin = ScreeningOrigin.Manual,
    int? SelectedCount = null,
    IReadOnlyList<NotApplicableSource>? NotApplicable = null,
    string? Scope = null)
{
    public ScreeningCoverage Coverage => ScreeningCoverage.Count(SelectedCount, NotApplicable?.Count,
        Searches.Select(s => (s.Status, s.FromCache, s.ErrorCode)));
}
