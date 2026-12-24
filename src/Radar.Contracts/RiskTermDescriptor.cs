namespace Radar.Contracts;

/// <summary>A term (or synonym) of a risk category in one language.</summary>
public sealed record RiskTermDescriptor
{
    public required string Language { get; init; }
    public required string Term { get; init; }
}
