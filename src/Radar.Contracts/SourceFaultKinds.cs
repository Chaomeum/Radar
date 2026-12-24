namespace Radar.Contracts;

/// <summary>Whose fault a failed attempt of a <see cref="SourceCallEvent"/> most likely was.</summary>
public static class SourceFaultKinds
{
    /// <summary>The source answered with a server error, refused the connection or stalled after we connected.</summary>
    public const string SourceDown = "SourceDown";

    /// <summary>DNS, routing, proxy or connect timeout: the path from the worker to the source is broken.</summary>
    public const string Network = "Network";

    /// <summary>The TLS handshake or the certificate of the source was rejected.</summary>
    public const string Tls = "Tls";

    /// <summary>The source refused us: 401/403, a firewall or anti-bot page, a captcha or a rate limit.</summary>
    public const string Blocked = "Blocked";

    /// <summary>The source answered but not with what the scraper expects: its format or address changed.</summary>
    public const string Changed = "Changed";

    /// <summary>Radar itself: a bug, bad configuration, a missing secret, a cancelled or expired search.</summary>
    public const string Ours = "Ours";

    /// <summary>The evidence does not tell whose fault it was.</summary>
    public const string Unknown = "Unknown";
}
