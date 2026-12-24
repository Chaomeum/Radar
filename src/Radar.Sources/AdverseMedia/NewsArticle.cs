namespace Radar.Sources.AdverseMedia;

/// <summary>A news article as the news provider returns it.</summary>
public sealed record NewsArticle
{
    public required string Title { get; init; }

    public string? Outlet { get; init; }
    public string? OutletUrl { get; init; }

    /// <summary>Link as returned by the provider (for Bing News, its click link).</summary>
    public required string Link { get; init; }

    /// <summary>Address of the article itself, taken from <see cref="Link"/>; null when it does not carry it.</summary>
    public string? ResolvedUrl { get; init; }

    public DateTimeOffset? PublishedAt { get; init; }

    /// <summary>Plain text of the excerpt the provider shows; null when empty.</summary>
    public string? Description { get; init; }

    /// <summary>The providers that returned the article (see <see cref="NewsProviders"/>); several once duplicates are merged.</summary>
    public IReadOnlyList<string> Providers { get; init; } = [];

    /// <summary>Addresses of other copies of the same piece of news merged into this one (syndication); kept as evidence.</summary>
    public IReadOnlyList<string> RelatedUrls { get; init; } = [];
}
