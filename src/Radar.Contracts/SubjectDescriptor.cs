namespace Radar.Contracts;

/// <summary>The subject to look up: only the four input fields of Radar.</summary>
public sealed record SubjectDescriptor
{
    public required Guid Id { get; init; }
    public required SubjectType Type { get; init; }
    public required string Name { get; init; }
    public string? Country { get; init; }
    public string? TaxId { get; init; }
}
