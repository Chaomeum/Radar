namespace Radar.Sources.AdverseMedia;

/// <summary>
/// Pace and circuit breaker for the news providers of AM, shared by every search of the worker (section
/// <c>Radar:Sources:NewsThrottling</c>; ADR 0011 step 7). They apply to every request to the provider hosts: the RSS
/// searches and the resolution of Google News links.
/// </summary>
public sealed class NewsThrottlingOptions
{
    public const string SectionName = "Radar:Sources:NewsThrottling";

    /// <summary>Off by default: every request goes out at once, as before.</summary>
    public bool Enabled { get; set; }

    public string GoogleHost { get; set; } = new Uri(AdverseMediaScraper.DefaultGoogleBaseUrl).Host;

    /// <summary>Requests a minute to <see cref="GoogleHost"/>; 0 leaves only the circuit breaker.</summary>
    public int GoogleRequestsPerMinute { get; set; } = 120;

    public string BingHost { get; set; } = new Uri(AdverseMediaScraper.DefaultBaseUrl).Host;

    /// <summary>Requests a minute to <see cref="BingHost"/>; 0 leaves only the circuit breaker.</summary>
    public int BingRequestsPerMinute { get; set; }

    /// <summary>
    /// Longest wait for a turn. Past it the request fails with <c>RateLimited</c> instead of using up the time budget of
    /// the search; an RSS search then counts as a failed query and a Google News link stays unresolved.
    /// </summary>
    public double MaxWaitSeconds { get; set; } = 10;

    /// <summary>Consecutive 429 or 503 responses of a provider that open its circuit.</summary>
    public int BreakAfter { get; set; } = 3;

    /// <summary>How long an open circuit rejects the requests to the provider, or its <c>Retry-After</c> if longer.</summary>
    public int BreakSeconds { get; set; } = 60;
}
