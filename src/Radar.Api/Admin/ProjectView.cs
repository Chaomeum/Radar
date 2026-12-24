namespace Radar.Api.Admin;

/// <summary>An application that consumes Radar, with the tenants it acts for.</summary>
/// <param name="Code">Application code (the X-Radar-Application header).</param>
/// <param name="Name">Application name.</param>
/// <param name="Tenants">Active tenants of the application.</param>
/// <param name="Color">Key of the curated palette (navy, burgundy, forest, plum, teal or umber); null when the portal derives it.</param>
public sealed record ProjectView(string Code, string Name, IReadOnlyList<ProjectTenantView> Tenants, string? Color = null);
