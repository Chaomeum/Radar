using System.Text.Json;
using Radar.Api.Domain.Screening;
using Radar.Contracts;

namespace Radar.Api.Screening;

/// <summary>The search in one source.</summary>
public sealed record SearchView(
    Guid Id,
    string Source,
    SearchStatus Status,
    bool FromCache,
    int Attempts,
    int? DurationMs,
    string? ErrorCode,
    string? ErrorMessage,
    DateTimeOffset? StartedAt,
    DateTimeOffset? CompletedAt,
    string ExecutionProfile,
    string? Topic,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ExpiresAt,
    string? Diagnosis,
    IReadOnlyList<SearchStep> Steps);
