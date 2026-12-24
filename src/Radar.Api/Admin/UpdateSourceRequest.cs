using System.Text.Json;
using System.Text.Json.Serialization;
using Radar.Contracts;

namespace Radar.Api.Admin;

/// <summary>Changes to a source of the catalog; a field that is omitted keeps its value.</summary>
public sealed class UpdateSourceRequest
{
    /// <summary>New description for the catalog.</summary>
    public string? Description { get; init; }

    /// <summary>Activates or deactivates the source for all tenants.</summary>
    public bool? IsActive { get; init; }

    /// <summary>Hours a result from the source is reused (0 = not reused).</summary>
    public int? CacheTtlHours { get; init; }

    /// <summary>Seconds a search on the source may take.</summary>
    public int? TimeoutSeconds { get; init; }

    /// <summary>Simultaneous searches per worker.</summary>
    public int? MaxConcurrency { get; init; }

    /// <summary>Source-specific settings (a JSON object); replaces the current ones.</summary>
    public JsonElement? Settings { get; init; }
}
