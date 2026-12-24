using System.Globalization;

namespace Radar.Sources.AdverseMedia;

/// <summary>
/// A market of Bing News (country and language) where the subject is searched.
/// The editions without country apply to every subject; the others only to subjects of that country.
/// </summary>
public sealed record NewsEdition
{
    /// <summary>ISO 3166-1 alpha-2 country the edition applies to; null for every country.</summary>
    public string? Country { get; init; }

    /// <summary>Market of Bing, e.g. <c>es-PE</c>.</summary>
    public required string Market { get; init; }

    /// <summary>ISO 639-1 language of the articles, e.g. <c>es</c>.</summary>
    public required string Language { get; init; }

    /// <summary>Peru in Spanish (only for Peruvian subjects) and United States in English (for every subject).</summary>
    public static IReadOnlyList<NewsEdition> Defaults { get; } =
    [
        new() { Country = "PE", Market = "es-PE", Language = "es" },
        new() { Country = "CL", Market = "es-CL", Language = "es" },
        new() { Country = "CO", Market = "es-CO", Language = "es" },
        new() { Country = "MX", Market = "es-MX", Language = "es" },
        new() { Country = "AR", Market = "es-AR", Language = "es" },
        new() { Country = "ES", Market = "es-ES", Language = "es" },
        new() { Country = null, Market = "en-US", Language = "en" },
    ];

    public bool AppliesTo(string? country) =>
        Country is null || string.Equals(Country, country, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The RSS search URL of Google News for this edition. The market gives the language and the region
    /// (<c>es-PE</c>: <c>hl=es-419&amp;gl=PE&amp;ceid=PE:es-419</c>); Google returns up to 100 results and does not paginate.
    /// </summary>
    public Uri GoogleSearchUri(Uri baseUri, string query)
    {
        ArgumentNullException.ThrowIfNull(baseUri);
        var parts = Market.Split('-', 2);
        var language = parts[0];
        var region = parts.Length > 1 ? parts[1].ToUpperInvariant() : "US";
        var hl = language == "es" && region != "ES" ? "es-419" : Market;
        var path = baseUri.AbsoluteUri.TrimEnd('/');
        return new Uri($"{path}/rss/search?q={Uri.EscapeDataString(query)}&hl={Uri.EscapeDataString(hl)}&gl={region}&ceid={region}:{Uri.EscapeDataString(hl)}");
    }

    /// <summary>The RSS search URL of this edition; <paramref name="first"/> is the position of the first result, from 1.</summary>
    public Uri SearchUri(Uri baseUri, string query, int first = 1)
    {
        ArgumentNullException.ThrowIfNull(baseUri);
        var path = baseUri.AbsoluteUri.TrimEnd('/');
        var page = first > 1 ? "&first=" + first.ToString(CultureInfo.InvariantCulture) : string.Empty;
        return new Uri($"{path}/news/search?q={Uri.EscapeDataString(query)}&format=rss&mkt={Uri.EscapeDataString(Market)}{page}");
    }
}
