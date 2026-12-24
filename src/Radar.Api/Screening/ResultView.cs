using System.Text.Json;
using Radar.Api.Domain.Screening;
using Radar.Contracts;

namespace Radar.Api.Screening;

/// <summary>The stored result: the payload of the source (its own versioned schema) and the normalized findings.</summary>
public sealed record ResultView(
    Guid Id,
    bool HasMatches,
    int MatchCount,
    string? Summary,
    DateTimeOffset RetrievedAt,
    DateTimeOffset ExpiresAt,
    int PayloadSchemaVersion,
    JsonElement Payload,
    IReadOnlyList<FindingView> Findings,
    IReadOnlyList<EvidenceView> Evidences,
    bool IsPartial);
