using System.Text.Json;
using System.Text.Json.Serialization;
using Radar.Contracts;

namespace Radar.Api.Admin;

/// <summary>A new tenant of Radar.</summary>
public sealed class CreateTenantRequest
{
    /// <summary>Unique tenant code: lowercase letters, digits and hyphens (for example <c>acme-pe</c>).</summary>
    public string? Code { get; init; }

    /// <summary>Tenant name.</summary>
    public string? Name { get; init; }
}
