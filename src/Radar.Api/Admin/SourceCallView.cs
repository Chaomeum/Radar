namespace Radar.Api.Admin;

/// <summary>One attempt against an external service while a source searched.</summary>
/// <param name="SourceCode">Source that made the call.</param>
/// <param name="Attempt">Attempt number, from 1.</param>
/// <param name="Outcome">Succeeded or Failed.</param>
/// <param name="ErrorCode">Stable error code when it failed.</param>
/// <param name="Retryable">Whether a failure could be retried.</param>
/// <param name="Host">Host of the service; never the full URL.</param>
/// <param name="HttpStatus">HTTP status of the answer, when there was one.</param>
/// <param name="DurationMs">Milliseconds the attempt took.</param>
/// <param name="RetryAfterSeconds">Wait the service asked for, if any.</param>
/// <param name="BackoffMs">Milliseconds the worker waited before the next attempt.</param>
/// <param name="Detail">Redacted explanation, at most 300 characters.</param>
/// <param name="FaultKind">Whose fault a failure most likely was: SourceDown, Network, Tls, Blocked, Changed, Ours or Unknown; null when the worker did not say.</param>
/// <param name="Phase">Step at which it failed (Dns, Connect, Tls, Request, Response, Parse), when known.</param>
/// <param name="ExceptionType">Exception type and error name that show it; never a message.</param>
/// <param name="At">When the result that carried it was stored.</param>
public sealed record SourceCallView(
    string SourceCode,
    int Attempt,
    string Outcome,
    string? ErrorCode,
    bool Retryable,
    string? Host,
    int? HttpStatus,
    int DurationMs,
    int? RetryAfterSeconds,
    int? BackoffMs,
    string? Detail,
    string? FaultKind,
    string? Phase,
    string? ExceptionType,
    DateTimeOffset At);
