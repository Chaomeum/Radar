using Radar.Api.Domain.Screening;

namespace Radar.Api.Infrastructure.Persistence;

/// <summary>A Kafka message stored in the same transaction as the search it requests; the relay publishes it.</summary>
public sealed class OutboxMessage
{
    public Guid Id { get; set; }

    public required string Topic { get; set; }

    public required string MessageKey { get; set; }

    public required string EventType { get; set; }

    public required string Payload { get; set; }

    public Guid? SourceSearchId { get; set; }

    public string? TraceParent { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset? PublishedAt { get; set; }

    /// <summary>When the relay gave up on it after too many failed attempts; a parked message is not published until it is replayed.</summary>
    public DateTimeOffset? ParkedAt { get; set; }

    public int Attempts { get; set; }

    public string? LastError { get; set; }

    /// <summary>The class of the search, which the priority policy of the relay serves first; interactive for the other messages.</summary>
    public SearchPriority Priority { get; set; }

    /// <summary>The tenant of the search, for the fair share between tenants; null for the other messages and the rows written before.</summary>
    public Guid? TenantId { get; set; }
}
