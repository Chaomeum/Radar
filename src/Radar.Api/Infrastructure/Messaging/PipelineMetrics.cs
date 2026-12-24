using System.Diagnostics.Metrics;

namespace Radar.Api.Infrastructure.Messaging;

/// <summary>
/// Signals of the asynchronous pipeline (API, outbox, Kafka, workers). The meter name starts with <c>ForensicHub.</c>, so the
/// chassis exports it. The gauges report the last <see cref="PipelineSnapshot"/> taken by <see cref="PipelineMonitor"/>;
/// the thresholds to alert on are in <c>docs/observability.md</c>.
/// </summary>
public static class PipelineMetrics
{
    /// <summary>The name of the meter.</summary>
    public const string MeterName = "ForensicHub.Radar.Pipeline";

    private static readonly Meter Meter = new(MeterName);
    private static PipelineSnapshot _snapshot = PipelineSnapshot.Empty;

    /// <summary>Searches that maintenance marked Expired because no worker answered in time.</summary>
    public static readonly Counter<long> SearchesExpired = Meter.CreateCounter<long>("radar.searches.expired", description: "Searches marked Expired because no worker answered within the timeout.");

    static PipelineMetrics()
    {
        Meter.CreateObservableGauge("radar.outbox.pending", () => Current.OutboxPending, description: "Outbox messages waiting to be published.");
        Meter.CreateObservableGauge("radar.outbox.parked.current", () => Current.OutboxParked, description: "Outbox messages parked until an operator replays them.");
        Meter.CreateObservableGauge("radar.outbox.oldest_age", () => Current.OutboxOldestAgeSeconds, unit: "s", description: "Age of the oldest unpublished outbox message.");
        Meter.CreateObservableGauge("radar.searches.in_flight", () => Current.SearchesInFlight, description: "Searches without a result yet.");
        Meter.CreateObservableGauge("radar.searches.oldest_in_flight_age", () => Current.OldestInFlightAgeSeconds, unit: "s", description: "Age of the oldest search without a result: queue and worker lag.");
    }

    /// <summary>The snapshot the gauges report.</summary>
    internal static PipelineSnapshot Current
    {
        get => Volatile.Read(ref _snapshot);
        set => Volatile.Write(ref _snapshot, value);
    }
}
