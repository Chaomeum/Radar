using System.Text.Json;
using System.Text.Json.Serialization;
using Radar.Contracts;

namespace Radar.Api.Admin;

/// <summary>Changes to a tenant; a field that is omitted keeps its value.</summary>
public sealed class UpdateTenantRequest
{
    /// <summary>New name.</summary>
    public string? Name { get; init; }

    /// <summary>Activates or deactivates the tenant. When deactivated, no application can act for it.</summary>
    public bool? IsActive { get; init; }
}
