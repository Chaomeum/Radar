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
    IReadOnlyList<SubjectResultsView> Subjects);
