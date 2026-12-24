namespace Radar.Api.Email;

/// <summary>Settings of the email channel (<c>Radar:Email</c>). It is off until it is enabled and has a sender.</summary>
public sealed class EmailOptions
{
    /// <summary>The configuration section.</summary>
    public const string SectionName = "Radar:Email";

    /// <summary>Provider that sends through SendGrid (HTTP API).</summary>
    public const string SendGridProvider = "SendGrid";

    /// <summary>Provider that writes every email as an <c>.eml</c> file, for local development without credentials.</summary>
    public const string FileProvider = "File";

    /// <summary>Whether emails are staged and sent. Off by default: nothing is emailed until the sender is configured.</summary>
    public bool Enabled { get; set; }

    /// <summary><c>SendGrid</c> or <c>File</c>.</summary>
    public string Provider { get; set; } = FileProvider;

    /// <summary>Sender address; with SendGrid it must be a verified sender or domain.</summary>
    public string? FromAddress { get; set; }

    /// <summary>Display name of the sender.</summary>
    public string FromName { get; set; } = "EY Radar";

    /// <summary>SendGrid API key. Never in the repository: it comes from the secret store (Key Vault) or an environment variable.</summary>
    public string? SendGridApiKey { get; set; }

    /// <summary>SendGrid mail endpoint.</summary>
    public string SendGridEndpoint { get; set; } = "https://api.sendgrid.com/v3/mail/send";

    /// <summary>Base URL of the portal, used for the links of the emails, with its path prefix if any (for example <c>https://radar.example.com/radar</c>). With SendGrid it must be the public https URL.</summary>
    public string PortalBaseUrl { get; set; } = "http://localhost:4300";

    /// <summary>Whether the emails to portal users (invitation, first sign-in) are staged. Off by default; it also needs the channel to be configured.</summary>
    public bool UserNotifications { get; set; }

    /// <summary>Folder where the <c>File</c> provider writes the emails.</summary>
    public string DropDirectory { get; set; } = "emails";

    /// <summary>Most recipient addresses a client may configure.</summary>
    public int MaxRecipients { get; set; } = 20;

    /// <summary>Pause between rounds when nothing is due.</summary>
    public int PollIntervalSeconds { get; set; } = 5;

    /// <summary>Maximum wait for the provider to answer.</summary>
    public int TimeoutSeconds { get; set; } = 20;

    /// <summary>Attempts before an email is marked Failed.</summary>
    public int MaxAttempts { get; set; } = 6;

    /// <summary>Emails claimed per round.</summary>
    public int BatchSize { get; set; } = 20;

    /// <summary>Rows of the Excel with the changes attached to the monitoring email; the rest are left out.</summary>
    public int MaxAttachmentRows { get; set; } = 5000;

    /// <summary>Size above which the Excel is not attached and the email says so.</summary>
    public int MaxAttachmentBytes { get; set; } = 5 * 1024 * 1024;

    /// <summary>Says why the channel can or cannot send, naming the missing settings (as environment variables) but never their values.</summary>
    public EmailConfigurationStatus Describe()
    {
        var missing = new List<string>();
        if (!Enabled)
        {
            missing.Add("Radar__Email__Enabled");
        }

        var sendGrid = string.Equals(Provider, SendGridProvider, StringComparison.OrdinalIgnoreCase);
        var file = string.Equals(Provider, FileProvider, StringComparison.OrdinalIgnoreCase);
        if (!sendGrid && !file)
        {
            missing.Add("Radar__Email__Provider");
        }

        if (string.IsNullOrWhiteSpace(FromAddress))
        {
            missing.Add("Radar__Email__FromAddress");
        }

        if (sendGrid && string.IsNullOrWhiteSpace(SendGridApiKey))
        {
            missing.Add("Radar__Email__SendGridApiKey");
        }

        var portalReachable = !sendGrid || IsPublicPortal(PortalBaseUrl);
        if (!portalReachable)
        {
            missing.Add("Radar__Email__PortalBaseUrl");
        }

        var issue = !Enabled ? EmailConfigurationIssue.NotEnabled
            : !sendGrid && !file ? EmailConfigurationIssue.UnknownProvider
            : string.IsNullOrWhiteSpace(FromAddress) ? EmailConfigurationIssue.MissingFromAddress
            : sendGrid && string.IsNullOrWhiteSpace(SendGridApiKey) ? EmailConfigurationIssue.MissingApiKey
            : !portalReachable ? EmailConfigurationIssue.MissingPortalBaseUrl
            : file ? EmailConfigurationIssue.FileProvider
            : EmailConfigurationIssue.Ready;
        return new EmailConfigurationStatus(issue, missing);
    }

    /// <summary>Whether the channel can send: enabled, with a sender and, for SendGrid, a key and the public URL of the portal.</summary>
    public bool IsConfigured => Describe().Issue is EmailConfigurationIssue.Ready or EmailConfigurationIssue.FileProvider;

    // Real mail must not carry links that only work on the machine of the reader.
    private static bool IsPublicPortal(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri)
        && uri.Scheme == Uri.UriSchemeHttps
        && !uri.IsLoopback
        && !string.Equals(uri.Host, "localhost", StringComparison.OrdinalIgnoreCase);
}
