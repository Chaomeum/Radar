using System.Text.Json;
using Radar.Contracts;

namespace Radar.Sources;

/// <summary>What a scraper found: the source detail (payload), the normalized findings and the evidences to store.</summary>
public sealed record SourceScrapeResult
{
    public required bool HasMatches { get; init; }
    public required int MatchCount { get; init; }
    public string? Summary { get; init; }
    public required int PayloadSchemaVersion { get; init; }
    public required JsonElement Payload { get; init; }
    public IReadOnlyList<FindingMessage> Findings { get; init; } = [];
    public IReadOnlyList<CapturedEvidence> Evidences { get; init; } = [];

    /// <summary>The source answered only in part (some of its queries failed); the result is never reused (ADR 0012).</summary>
    public bool IsPartial { get; init; }

    /// <summary>Serializes a payload record with the contract JSON settings.</summary>
    public static JsonElement ToPayload<T>(T payload) => JsonSerializer.SerializeToElement(payload, ContractJson.Options);
}
