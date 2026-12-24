namespace Radar.Sources.AdverseMedia;

/// <summary>The news providers adverse media searches (setting <c>providers</c>).</summary>
public static class NewsProviders
{
    /// <summary>Bing News RSS.</summary>
    public const string Bing = "bing";

    /// <summary>Google News RSS.</summary>
    public const string Google = "google";

    /// <summary>Providers used when the setting is absent.</summary>
    public static IReadOnlyList<string> Defaults { get; } = [Bing, Google];

    /// <summary>Display name of a provider.</summary>
    public static string DisplayName(string provider) => provider switch
    {
        Bing => "Bing News",
        Google => "Google News",
        _ => provider,
    };
}
