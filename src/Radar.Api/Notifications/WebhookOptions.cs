namespace Radar.Api.Notifications;

/// <summary>Settings of the delivery of webhooks (<c>Radar:Webhooks</c>).</summary>
public sealed class WebhookOptions
{
    /// <summary>The configuration section.</summary>
    public const string SectionName = "Radar:Webhooks";

    /// <summary>Whether the dispatcher runs. Off, the deliveries stay Pending until it is enabled.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Pause between rounds when nothing is due.</summary>
    public int PollIntervalSeconds { get; set; } = 2;

    /// <summary>Maximum wait for the application to answer a delivery.</summary>
    public int TimeoutSeconds { get; set; } = 10;

    /// <summary>Attempts before a delivery is marked Failed.</summary>
    public int MaxAttempts { get; set; } = 8;

    /// <summary>Receivers (applications) served at the same time, so a slow one does not delay the rest.</summary>
    public int MaxParallelReceivers { get; set; } = 8;

    /// <summary>Deliveries claimed per round.</summary>
    public int BatchSize { get; set; } = 20;

    /// <summary>
    /// Whether <c>http</c> to the machine itself is a valid webhook URL (a receiver on the developer's machine). Off by
    /// default: only <c>appsettings.Development.json</c> turns it on, so QA and production never call internal addresses.
    /// </summary>
    public bool AllowLocalReceivers { get; set; }

    /// <summary>
    /// The secrets that sign the webhooks, by the <c>webhookSecretRef</c> of each application
    /// (<c>Radar__Webhooks__Secrets__{ref}</c> in the environment; Key Vault later). They never go to the database.
    /// </summary>
    public Dictionary<string, string> Secrets { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The previous secret of an application while it is being rotated (<c>Radar__Webhooks__PreviousSecrets__{ref}</c>). While it
    /// is set, every webhook carries two signatures, so the receiver can switch secrets without losing deliveries.
    /// </summary>
    public Dictionary<string, string> PreviousSecrets { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The public base URL of this API (for example <c>https://radar.example.com</c>). The links of a webhook are built on it so the
    /// receiver can call them as they come. Unset, they stay relative to the API.
    /// </summary>
    public string? PublicBaseUrl { get; set; }
}
