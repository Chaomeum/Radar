using Radar.Contracts;

namespace Radar.Sources.Sanctions;

/// <summary>A possible match and the data of the list entry.</summary>
public sealed record SanctionsMatchPayload
{
    public required string EntryId { get; init; }
    public required string Name { get; init; }
    public required string MatchedName { get; init; }
    public required SanctionsEntryKind Kind { get; init; }
    public required SanctionsMatchKind MatchType { get; init; }
    public required decimal Score { get; init; }
    public required decimal NameScore { get; init; }
    public string? MatchedDocument { get; init; }
    public IReadOnlyList<string> Programs { get; init; } = [];
    public IReadOnlyList<string> Aliases { get; init; } = [];
    public string? Remarks { get; init; }
    public DateOnly? ListedOn { get; init; }
    public string? ReferenceNumber { get; init; }
    public IReadOnlyList<string> Nationalities { get; init; } = [];
    public string? DetailsUrl { get; init; }
}
