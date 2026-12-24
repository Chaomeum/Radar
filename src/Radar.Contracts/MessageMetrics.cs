using System.Diagnostics.Metrics;

namespace Radar.Contracts;

/// <summary>Counts the Kafka messages a consumer rejects, so a producer on a version this consumer does not read shows up on a dashboard.</summary>
public static class MessageMetrics
{
    /// <summary>Name of the meter, the chassis collects every meter that starts with ForensicHub..</summary>
    public const string MeterName = "ForensicHub.Radar.Messaging";

    private static readonly Meter Meter = new(MeterName);

    private static readonly Counter<long> RejectedCounter = Meter.CreateCounter<long>(
        "radar.messages.rejected",
        description: "Messages sent to the dead letters because they could not be read, had a wrong event-type or an unsupported schema version.");

    /// <summary>Counts one rejected message.</summary>
    /// <param name="topic">The topic the message came from.</param>
    /// <param name="reason">One of <see cref="MessageCompatibility"/> reason constants.</param>
    public static void Rejected(string topic, string reason) =>
        RejectedCounter.Add(1, new KeyValuePair<string, object?>("topic", topic), new KeyValuePair<string, object?>("reason", reason));
}
