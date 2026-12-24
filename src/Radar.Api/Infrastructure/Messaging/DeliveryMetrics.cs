using System.Diagnostics.Metrics;

namespace Radar.Api.Infrastructure.Messaging;

/// <summary>
/// Counters of the delivery pipeline. The meter name starts with <c>ForensicHub.</c>, so the chassis exports it. Alert when
/// either counter increases: a parked outbox message is a search that will not run until someone replays it, and a failed
/// webhook is a receiver that did not get its result.
/// </summary>
public static class DeliveryMetrics
{
    /// <summary>The name of the meter.</summary>
    public const string MeterName = "ForensicHub.Radar.Delivery";

    private static readonly Meter Meter = new(MeterName);

    /// <summary>Outbox messages that the relay parked after too many failed attempts.</summary>
    public static readonly Counter<long> OutboxParked = Meter.CreateCounter<long>("radar.outbox.parked", description: "Outbox messages parked after repeated publish failures.");

    /// <summary>Search messages the relay held back because their source was already at its global <c>maxConcurrency</c>.</summary>
    public static readonly Counter<long> SearchesDeferred = Meter.CreateCounter<long>("radar.outbox.searches_deferred", description: "Search messages held back by the global source concurrency limit.");

    /// <summary>Webhook deliveries that ended Failed (attempts exhausted or abandoned).</summary>
    public static readonly Counter<long> WebhooksFailed = Meter.CreateCounter<long>("radar.webhooks.failed", description: "Webhook deliveries that ended Failed.");
}
