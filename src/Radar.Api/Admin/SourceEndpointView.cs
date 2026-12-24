using System.Text.Json.Serialization;

namespace Radar.Api.Admin;

/// <summary>An address a source queries, one key of its settings.</summary>
/// <param name="Key">Path of the key in the settings (<c>listUrl</c>, <c>nested.homeUrl</c>).</param>
/// <param name="Url">The address now in use.</param>
/// <param name="IsDefault">Whether it equals the value the source started with; omitted when that value is not known (the key was added later).</param>
/// <param name="UpdatedAt">When it last changed; null if it never did.</param>
/// <param name="UpdatedBy">Who last changed it; null if it never changed.</param>
public sealed record SourceEndpointView(
    string Key,
    string Url,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? IsDefault,
    DateTimeOffset? UpdatedAt,
    string? UpdatedBy);
