namespace Radar.Api.Admin;

/// <summary>An outbox message that the relay parked: a search that will not run until someone replays it.</summary>
/// <param name="Id">Message id.</param>
/// <param name="Topic">Kafka topic it was going to.</param>
/// <param name="MessageKey">Message key (the search id).</param>
/// <param name="EventType">Event type.</param>
/// <param name="SourceSearchId">Search it requested.</param>
/// <param name="Attempts">Publish attempts.</param>
/// <param name="LastError">Last Kafka error.</param>
/// <param name="CreatedAt">When it was created.</param>
/// <param name="ParkedAt">When it was parked.</param>
public sealed record OutboxMessageView(
    Guid Id,
    string Topic,
    string MessageKey,
    string EventType,
    Guid? SourceSearchId,
    int Attempts,
    string? LastError,
    DateTimeOffset CreatedAt,
    DateTimeOffset ParkedAt);
