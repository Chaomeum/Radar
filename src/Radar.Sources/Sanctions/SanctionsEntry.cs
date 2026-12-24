namespace Radar.Sources.Sanctions;

/// <summary>One entry of a sanctions list (OFAC SDN or the UN consolidated list).</summary>
public sealed record SanctionsEntry
{
    public required string ListCode { get; init; }
    public required string EntryId { get; init; }
    public required string PrimaryName { get; init; }
    public required SanctionsEntryKind Kind { get; init; }
    public IReadOnlyList<string> Aliases { get; init; } = [];
    public IReadOnlyList<string> Programs { get; init; } = [];
    public string? Remarks { get; init; }

    /// <summary>Document numbers (tax IDs, passports, national IDs), without dashes or dots.</summary>
    public IReadOnlyList<string> Documents { get; init; } = [];

    public DateOnly? ListedOn { get; init; }
    public string? ReferenceNumber { get; init; }
    public IReadOnlyList<string> Nationalities { get; init; } = [];
    public string? DetailsUrl { get; init; }
}
