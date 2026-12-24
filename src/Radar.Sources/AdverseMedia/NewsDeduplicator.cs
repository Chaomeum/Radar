using Radar.Contracts;

namespace Radar.Sources.AdverseMedia;

/// <summary>
/// Merges the articles several providers (or editions) returned for the same piece of news: the same address, or the
/// same title. The first copy is kept, completed with what the others add, and it records every provider.
/// </summary>
public static class NewsDeduplicator
{
    public static IReadOnlyList<NewsArticle> Merge(IEnumerable<NewsArticle> articles)
    {
        ArgumentNullException.ThrowIfNull(articles);

        var merged = new List<NewsArticle>();
        var byUrl = new Dictionary<string, int>(StringComparer.Ordinal);
        var byTitle = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var article in articles)
        {
            var urlKey = UrlKey(article.ResolvedUrl ?? article.Link);
            var titleKey = TitleKey(article);
            if (!byUrl.TryGetValue(urlKey, out var index) && !byTitle.TryGetValue(titleKey, out index))
            {
                merged.Add(article);
                byUrl[urlKey] = merged.Count - 1;
                byTitle[titleKey] = merged.Count - 1;
                continue;
            }

            var kept = merged[index];
            merged[index] = kept with
            {
                ResolvedUrl = kept.ResolvedUrl ?? article.ResolvedUrl,
                Description = kept.Description ?? article.Description,
                Outlet = kept.Outlet ?? article.Outlet,
                OutletUrl = kept.OutletUrl ?? article.OutletUrl,
                PublishedAt = kept.PublishedAt ?? article.PublishedAt,
                Providers = [.. kept.Providers.Union(article.Providers, StringComparer.Ordinal)],
                RelatedUrls = [.. kept.RelatedUrls.Concat(article.RelatedUrls).Concat(urlKey == UrlKey(kept.ResolvedUrl ?? kept.Link) ? [] : [article.ResolvedUrl ?? article.Link]).Distinct(StringComparer.Ordinal)],
            };
            byUrl.TryAdd(urlKey, index);
            byTitle.TryAdd(titleKey, index);
        }

        return merged;
    }

    /// <summary>The address without scheme, <c>www.</c>, fragment, trailing slash and tracking parameters.</summary>
    public static string UrlKey(string url)
    {
        ArgumentNullException.ThrowIfNull(url);
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            return url.Trim();
        }

        var host = uri.Host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? uri.Host[4..] : uri.Host;
        var query = string.Join(
            '&',
            uri.Query.TrimStart('?')
                .Split('&', StringSplitOptions.RemoveEmptyEntries)
                .Where(parameter => !IsTracking(parameter))
                .Order(StringComparer.Ordinal));
        return string.Concat(host.ToUpperInvariant(), uri.AbsolutePath.TrimEnd('/'), query.Length == 0 ? string.Empty : "?" + query);
    }

    private static string TitleKey(NewsArticle article) => NameNormalizer.Basic(article.Title);

    private static bool IsTracking(string parameter) =>
        parameter.StartsWith("utm_", StringComparison.OrdinalIgnoreCase)
        || parameter.StartsWith("fbclid=", StringComparison.OrdinalIgnoreCase)
        || parameter.StartsWith("gclid=", StringComparison.OrdinalIgnoreCase)
        || parameter.StartsWith("oc=", StringComparison.OrdinalIgnoreCase);
}
