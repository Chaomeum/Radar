namespace Radar.Api.Infrastructure.Messaging;

/// <summary>Settings of the relay that publishes the outbox to Kafka (<c>Radar:Outbox</c>).</summary>
public sealed class OutboxOptions
{
    /// <summary>The configuration section.</summary>
    public const string SectionName = "Radar:Outbox";

    /// <summary>Whether the relay runs. Off, the searches stay Pending until maintenance expires them.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Pause between rounds when the outbox is empty.</summary>
    public int PollIntervalMilliseconds { get; set; } = 1000;

    /// <summary>Messages published per transaction.</summary>
    public int BatchSize { get; set; } = 50;

    /// <summary>
    /// Maximum wait for Kafka to acknowledge a message. It is short on purpose: the batch holds a transaction while it
    /// publishes, and the default of librdkafka is five minutes.
    /// </summary>
    public int PublishTimeoutSeconds { get; set; } = 30;

    /// <summary>
    /// Failed attempts after which a message is parked, so it stops holding the batch. It only counts while the broker is
    /// healthy (other messages of the same round were published); an outage never parks anything.
    /// </summary>
    public int MaxAttempts { get; set; } = 10;

    /// <summary>
    /// Whether the relay releases at most <c>maxConcurrency</c> searches of a source at once across all workers (D-10). The
    /// count is the searches in <c>Running</c> state of that source in the database, so it holds with any number of worker
    /// replicas. Turn it off only to go back to the per-process limit of each worker.
    /// </summary>
    public bool EnforceSourceConcurrency { get; set; } = true;

    /// <summary>
    /// The order in which the relay takes the pending messages (<c>Radar:Outbox:DispatchPolicy</c>, ADR 0011 steps 2 and 3):
    /// <see cref="OutboxDispatchMode.Fifo"/> (default) by creation time, <see cref="OutboxDispatchMode.Priority"/>
    /// interactive searches first with <see cref="BulkShare"/> of each batch kept for the bulk ones, or
    /// <see cref="OutboxDispatchMode.PriorityFair"/> the same with the tenants taking turns within each class.
    /// </summary>
    public OutboxDispatchMode DispatchPolicy { get; set; } = OutboxDispatchMode.Fifo;

    /// <summary>
    /// Fraction of each batch kept for the bulk searches with the priority policy, so they never starve
    /// (<c>Radar:Outbox:BulkShare</c>, 0.2). At least one message while bulk searches wait; 0 serves them only when no
    /// interactive search waits. The interactive searches take the part the bulk ones do not use.
    /// </summary>
    public double BulkShare { get; set; } = 0.2;

    /// <summary>
    /// Partitions of the topics the API creates when they do not exist (<c>Radar:Outbox:TopicPartitions</c>). Keep it equal to
    /// <c>Radar:Worker:Partitions</c>; changing it does not alter a topic that already exists.
    /// </summary>
    public int TopicPartitions { get; set; } = 3;

    /// <summary>
    /// Which sources go to the topic of the <c>Slow</c> profile (<c>Radar:Outbox:SlowSources</c>, ADR 0011 step 5); off by
    /// default. Turn it on only once the workers read <c>Slow</c>.
    /// </summary>
    public SlowSourcesOptions SlowSources { get; set; } = new();

    /// <summary>Days that published messages are kept before maintenance purges them.</summary>
    public int RetentionDays { get; set; } = 7;
}
