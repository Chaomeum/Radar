namespace Radar.Api.Admin;

/// <summary>An application of the master list.</summary>
/// <param name="Code">Application code.</param>
/// <param name="Name">Application name.</param>
/// <param name="Description">Short description.</param>
public sealed record ApplicationCatalogItem(string Code, string Name, string? Description);
