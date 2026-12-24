namespace Radar.Api.Infrastructure.Persistence;

/// <summary>One attempt a worker made against a source, as reported in its result message. Host only, redacted detail.</summary>
public sealed class SourceSearchCall
{
    public Guid Id { get; set; }

    public Guid TenantId { get; set; }

    public Guid ScreeningRequestId { get; set; }

    public Guid SourceSearchId { get; set; }

    public required string SourceCode { get; set; }

    public int Attempt { get; set; }

    public required string Outcome { get; set; }

    public string? ErrorCode { get; set; }

    public bool Retryable { get; set; }

    public string? Host { get; set; }

    public int? HttpStatus { get; set; }

    public int DurationMs { get; set; }

    public int? RetryAfterSeconds { get; set; }

    public int? BackoffMs { get; set; }

    public string? Detail { get; set; }

    public string? FaultKind { get; set; }

    public string? Phase { get; set; }

    public string? ExceptionType { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}
