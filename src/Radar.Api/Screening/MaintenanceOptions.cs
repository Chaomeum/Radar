namespace Radar.Api.Screening;

/// <summary>Settings of the maintenance of the screenings (<c>Radar:Maintenance</c>).</summary>
public sealed class MaintenanceOptions
{
    /// <summary>The configuration section.</summary>
    public const string SectionName = "Radar:Maintenance";

    /// <summary>Whether the maintenance runs. Off, a search whose worker never answers keeps its screening open.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Pause between rounds.</summary>
    public int IntervalSeconds { get; set; } = 30;

    /// <summary>
    /// Minutes after which a search without an answer is marked Expired: counted from its creation, or from its dispatch to
    /// the workers with <see cref="DeadlineFromDispatch"/>.
    /// </summary>
    public int SearchTimeoutMinutes { get; set; } = 15;

    /// <summary>
    /// Whether the execution deadline counts from the moment the relay publishes the search instead of from its creation. On,
    /// a search waiting in the outbox (behind the concurrency limit of its source) has <see cref="QueueTimeoutMinutes"/>
    /// instead, and the relay expires a request whose deadline has passed instead of publishing it.
    /// </summary>
    public bool DeadlineFromDispatch { get; set; }

    /// <summary>With <see cref="DeadlineFromDispatch"/>, minutes since its creation a search may wait to be published.</summary>
    public int QueueTimeoutMinutes { get; set; } = 60;

    /// <summary>Hours an <c>Idempotency-Key</c> is remembered, per application, tenant and key; after that the key can be reused.</summary>
    public int IdempotencyKeyRetentionHours { get; set; } = 24;

    /// <summary>Days the call log of the external services (<c>source_search_calls</c>) is kept before it is purged.</summary>
    public int SourceCallRetentionDays { get; set; } = 30;
}
