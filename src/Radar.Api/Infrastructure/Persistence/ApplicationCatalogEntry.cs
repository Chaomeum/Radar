namespace Radar.Api.Infrastructure.Persistence;

/// <summary>An application that can be connected to Radar; a client application is created from one of these.</summary>
public sealed class ApplicationCatalogEntry
{
    public required string Code { get; set; }

    public required string Name { get; set; }

    public string? Description { get; set; }

    public bool IsActive { get; set; } = true;
}
