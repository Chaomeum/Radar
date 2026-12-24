using System.Text.Json;
using System.Text.Json.Serialization;
using Radar.Contracts;

namespace Radar.Api.Admin;

/// <summary>A tenant as EY administers it.</summary>
/// <param name="Id">Tenant id.</param>
/// <param name="Code">Tenant code (the X-Radar-Tenant header).</param>
/// <param name="Name">Name.</param>
/// <param name="IsActive">Whether it is active.</param>
/// <param name="Applications">Codes of the applications that can act for it.</param>
/// <param name="CreatedAt">When it was created.</param>
/// <param name="UpdatedAt">When it last changed.</param>
/// <param name="Version">Version of the record: the same value as the <c>ETag</c> header; send it back in <c>If-Match</c> to avoid overwriting another change.</param>
/// <param name="LogoVersion">Version of the client logo (the <c>ETag</c> of <c>GET /api/v1/me/tenants/{code}/logo</c>); null when it has none.</param>
public sealed record TenantAdminView(
    Guid Id,
    string Code,
    string Name,
    bool IsActive,
    IReadOnlyList<string> Applications,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    string Version,
    string? LogoVersion = null);
