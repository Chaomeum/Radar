namespace Radar.Api.Infrastructure.Messaging;

/// <summary>What the asynchronous pipeline looked like at one moment, as the database sees it.</summary>
/// <param name="OutboxPending">Messages saved in the outbox that the relay has not published and has not parked.</param>
/// <param name="OutboxParked">Messages the relay gave up on; they wait for an operator to replay them.</param>
/// <param name="OutboxOldestAgeSeconds">Age of the oldest pending message, 0 when there is none.</param>
/// <param name="SearchesInFlight">Searches that are Pending or Running: published or waiting to be, and without a result yet.</param>
/// <param name="OldestInFlightAgeSeconds">Age of the oldest search in flight, 0 when there is none. It is the end-to-end lag of the queue and the workers.</param>
public sealed record PipelineSnapshot(
    int OutboxPending,
    int OutboxParked,
    double OutboxOldestAgeSeconds,
    int SearchesInFlight,
    double OldestInFlightAgeSeconds)
{
    /// <summary>The snapshot before the first sample: nothing is waiting.</summary>
    public static PipelineSnapshot Empty { get; } = new(0, 0, 0, 0, 0);
}
