namespace Radar.Api.Admin;

/// <summary>A tenant of an application, as the portal lists it.</summary>
/// <param name="Code">Tenant code.</param>
/// <param name="Name">Tenant name.</param>
/// <param name="LogoVersion">Version of its logo, for <c>GET /api/v1/me/tenants/{code}/logo</c>; null when it has none.</param>
public sealed record ProjectTenantView(string Code, string Name, string? LogoVersion = null);
