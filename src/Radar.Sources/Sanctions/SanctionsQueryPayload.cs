using Radar.Contracts;

namespace Radar.Sources.Sanctions;

/// <summary>What was searched.</summary>
public sealed record SanctionsQueryPayload
{
    public required string Name { get; init; }
    public required string NormalizedName { get; init; }
    public required SubjectType Type { get; init; }
    public string? TaxId { get; init; }
}
