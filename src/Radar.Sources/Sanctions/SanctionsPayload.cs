using Radar.Contracts;

namespace Radar.Sources.Sanctions;

/// <summary>Payload of the sanctions lists (schema v1): the list screened, the query and every possible match.</summary>
public sealed record SanctionsPayload
{
    public const int SchemaVersion = 1;

    public required string List { get; init; }
    public required string ListUrl { get; init; }
    public DateTimeOffset? ListDate { get; init; }
    public required DateTimeOffset RetrievedAt { get; init; }

    /// <summary>Entries of the same kind as the subject (individuals for people, entities for companies).</summary>
    public required int EntriesScreened { get; init; }

    public bool? OtherTypeNameMatch { get; init; }
    public required decimal MinScore { get; init; }
    public required SanctionsQueryPayload Query { get; init; }
    public required IReadOnlyList<SanctionsMatchPayload> Matches { get; init; }
}
