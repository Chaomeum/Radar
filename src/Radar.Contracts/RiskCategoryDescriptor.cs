namespace Radar.Contracts;

/// <summary>A risk category of the taxonomy, with its short definition and its terms.</summary>
public sealed record RiskCategoryDescriptor
{
    /// <summary>Number of the category in the EY risk map, from 1 to 14.</summary>
    public required int Number { get; init; }

    public required string Code { get; init; }
    public required string Name { get; init; }
    public required string Definition { get; init; }
    public required string DefaultSeverity { get; init; }
    public IReadOnlyList<RiskTermDescriptor> Terms { get; init; } = [];
}
