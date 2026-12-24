namespace Radar.Sources;

/// <summary>A search that failed for a known reason.</summary>
public sealed class SourceException : Exception
{
    /// <param name="errorCode">One of <see cref="Contracts.SearchErrorCodes"/>.</param>
    /// <param name="message">What happened, readable by an analyst.</param>
    /// <param name="retryable">Whether trying again may succeed.</param>
    /// <param name="innerException">The original error, if any.</param>
    public SourceException(string errorCode, string message, bool retryable, Exception? innerException = null)
        : base(message, innerException)
    {
        ErrorCode = errorCode;
        Retryable = retryable;
    }

    public string ErrorCode { get; }
    public bool Retryable { get; }

    /// <summary>How long the source asked to wait before trying again (<c>Retry-After</c>), when it did.</summary>
    public TimeSpan? RetryAfter { get; init; }

    /// <summary>The HTTP status the source answered with, when there was one (for the call log).</summary>
    public int? HttpStatus { get; init; }

    /// <summary>The host the failed request went to, when known (for the call log); never a path or query.</summary>
    public string? Host { get; init; }

    /// <summary>Whose fault it was and where, when the scraper knows; otherwise it is derived from the inner exception and the error code.</summary>
    public SourceFault? Fault { get; init; }
}
