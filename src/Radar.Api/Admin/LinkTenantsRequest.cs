using System.Text.Json;
using System.Text.Json.Serialization;
using Radar.Contracts;

namespace Radar.Api.Admin;

/// <summary>The tenants for which an application can act; it replaces the current ones.</summary>
public sealed class LinkTenantsRequest
{
    /// <summary>Tenant codes (may be empty).</summary>
    public IReadOnlyList<string>? Tenants { get; init; }
}
