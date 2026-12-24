using System.Text.Json;

namespace Radar.Contracts;

/// <summary>A search the worker finished, with or without matches (topic <c>radar.search.completed</c>).</summary>
public sealed record SearchCompletedMessage
{
    public const int CurrentSchemaVersion = 1;

    public int SchemaVersion { get; init; } = CurrentSchemaVersion;
    public required Guid MessageId { get; init; }
    public required Guid SearchId { get; init; }
    public required Guid ResultId { get; init; }
    public required string SourceCode { get; init; }
    public required bool HasMatches { get; init; }
    public required int MatchCount { get; init; }
    public string? Summary { get; init; }
    public required int PayloadSchemaVersion { get; init; }

    /// <summary>The detail of the source, in the JSON its payload schema version describes.</summary>
    public required JsonElement Payload { get; init; }

    public IReadOnlyList<FindingMessage> Findings { get; init; } = [];
    public IReadOnlyList<EvidenceMessage> Evidences { get; init; } = [];

    /// <summary>
    /// The source answered only in part (for example, some of its queries were rate limited or failed). Optional: older
    /// workers omit it, which means complete. A partial result is stored and shown but never reused (ADR 0012).
    /// </summary>
    public bool IsPartial { get; init; }

    /// <summary>
    /// One event per attempt against the source, for the call log. Optional: older workers, and workers with
    /// <c>Radar:Diagnostics:CaptureCalls</c> off, omit it. At most <see cref="SourceCallRedactor.MaxEventsPerSearch"/>.
    /// </summary>
    public IReadOnlyList<SourceCallEvent>? Calls { get; init; }

    public required int DurationMs { get; init; }
    public required int Attempts { get; init; }
    public required DateTimeOffset CompletedAt { get; init; }
}
