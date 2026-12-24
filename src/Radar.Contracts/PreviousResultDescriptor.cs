using System.Text.Json;

namespace Radar.Contracts;

/// <summary>
/// The last complete result of the same subject and source of the tenant, attached to a search request as input of the source
/// (ADR 0012, point 4). The source queries its providers again and decides what of it still holds; a source that does not use
/// it ignores it.
/// </summary>
public sealed record PreviousResultDescriptor
{
    /// <summary>When the source produced the previous result.</summary>
    public required DateTimeOffset RetrievedAt { get; init; }

    /// <summary>The schema version of <see cref="Payload"/>; always the current one of the source.</summary>
    public required int PayloadSchemaVersion { get; init; }

    /// <summary>The detail of the previous result, as the source stored it.</summary>
    public required JsonElement Payload { get; init; }

    /// <summary>
    /// <see cref="ReuseMode.Shadow"/>: the source only compares what it would reuse and serves the live answer;
    /// <see cref="ReuseMode.On"/>: the source may serve what it reuses. Never <see cref="ReuseMode.Off"/>: then nothing is attached.
    /// </summary>
    public required ReuseMode Mode { get; init; }
}
