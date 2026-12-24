using System.Text.Json;
using System.Text.Json.Serialization;
using Radar.Contracts;

namespace Radar.Api.Admin;

/// <summary>A tenant for which an application acts, with the sources it chose in that application.</summary>
/// <param name="Code">Tenant code (the X-Radar-Tenant header).</param>
/// <param name="Name">Tenant name.</param>
/// <param name="IsActive">Whether the tenant is active.</param>
/// <param name="Sources">Codes of the sources the tenant uses when searching from this application.</param>
public sealed record LinkedTenantView(string Code, string Name, bool IsActive, IReadOnlyList<string> Sources);
