using System.Text.Json;

namespace Radar.Contracts;

/// <summary>What a worker needs to know about the source to query.</summary>
public sealed record SourceDescriptor
{
    public required string Code { get; init; }
    public required int TimeoutSeconds { get; init; }
    public required int MaxConcurrency { get; init; }
    public required int PayloadSchemaVersion { get; init; }

    /// <summary>The <c>sources.settings</c> JSON of the catalog.</summary>
    public JsonElement? Settings { get; init; }
}
