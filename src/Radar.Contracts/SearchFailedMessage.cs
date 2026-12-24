namespace Radar.Contracts;

/// <summary>A search the worker could not finish (topic <c>radar.search.failed</c>).</summary>
public sealed record SearchFailedMessage
{
    public const int CurrentSchemaVersion = 1;

    public int SchemaVersion { get; init; } = CurrentSchemaVersion;
    public required Guid MessageId { get; init; }
    public required Guid SearchId { get; init; }
    public required string SourceCode { get; init; }

    /// <summary>One of <see cref="SearchErrorCodes"/>.</summary>
    public required string ErrorCode { get; init; }

    public required string ErrorMessage { get; init; }
    public required bool Retryable { get; init; }

    /// <summary>One event per attempt against the source; optional, see <see cref="SearchCompletedMessage.Calls"/>.</summary>
    public IReadOnlyList<SourceCallEvent>? Calls { get; init; }

    public required int DurationMs { get; init; }
    public required int Attempts { get; init; }
    public required DateTimeOffset FailedAt { get; init; }
}
