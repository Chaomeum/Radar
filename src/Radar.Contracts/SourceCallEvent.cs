namespace Radar.Contracts;

/// <summary>
/// One attempt of a worker against a source, for the call log of the execution history. It carries only what an
/// operator needs to tell why a search failed: never a path, a query string or subject data. Optional on the messages
/// (older workers omit it) and written only when <c>Radar:Diagnostics:CaptureCalls</c> is on.
/// </summary>
public sealed record SourceCallEvent
{
    /// <summary>The attempt number, starting at 1.</summary>
    public required int Attempt { get; init; }

    /// <summary>One of <see cref="SourceCallOutcomes"/>.</summary>
    public required string Outcome { get; init; }

    /// <summary>One of <see cref="SearchErrorCodes"/> when the attempt failed; null when it succeeded.</summary>
    public string? ErrorCode { get; init; }

    /// <summary>Whether the worker considered that trying again might succeed.</summary>
    public bool Retryable { get; init; }

    /// <summary>The host the source answered from or was reached at (never a path or query), when it is known.</summary>
    public string? Host { get; init; }

    /// <summary>The HTTP status of the answer, when there was one.</summary>
    public int? HttpStatus { get; init; }

    public required int DurationMs { get; init; }

    /// <summary>The <c>Retry-After</c> the source asked for, in seconds, when it sent one.</summary>
    public int? RetryAfterSeconds { get; init; }

    /// <summary>The wait the worker applied before the next attempt, in milliseconds; null on the last attempt.</summary>
    public int? BackoffMs { get; init; }

    /// <summary>A redacted explanation of at most <see cref="SourceCallRedactor.MaxDetailLength"/> characters.</summary>
    public string? Detail { get; init; }

    /// <summary>One of <see cref="SourceFaultKinds"/> when the attempt failed. Optional: older workers omit it.</summary>
    public string? FaultKind { get; init; }

    /// <summary>One of <see cref="SourceCallPhases"/> where the attempt failed, when known.</summary>
    public string? Phase { get; init; }

    /// <summary>The exception type and, for sockets and HTTP errors, its error name (e.g. <c>SocketException:HostNotFound</c>); never a message.</summary>
    public string? ExceptionType { get; init; }
}
