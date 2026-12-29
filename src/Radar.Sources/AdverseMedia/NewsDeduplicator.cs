namespace Radar.Sources.AdverseMedia;

/// <summary>Combine appearances of one canonical URL. Titles alone cannot establish identity.</summary>
public static class NewsDeduplicator
{
    public static IReadOnlyList<NewsArticle> Merge(IEnumerable<NewsArticle> articles)
    {
        ArgumentNullException.ThrowIfNull(articles);

        return articles.GroupBy(article => UrlKey(article.ResolvedUrl ?? article.Link), StringComparer.Ordinal)
            .Select(group =>
            {
                // Keep the selected excerpt and headline together, even when feeds disagree.
                var copies = group.OrderByDescending(article => article.PublishedAt)
                    .ThenByDescending(article => article.Description?.Length ?? 0)
                    .ThenBy(article => article.Title, StringComparer.Ordinal)
                    .ThenBy(article => article.Description, StringComparer.Ordinal)
                    .ThenBy(article => article.Link, StringComparer.Ordinal)
                    .ToList();
                return copies[0] with
                {
                    Providers = [.. group.SelectMany(article => article.Providers).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)],
                    Appearances = [.. copies.SelectMany(article => article.Appearances)],
                };
            }).ToList();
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

    private static bool IsTracking(string parameter) =>
        parameter.StartsWith("utm_", StringComparison.OrdinalIgnoreCase)
        || parameter.StartsWith("fbclid=", StringComparison.OrdinalIgnoreCase)
        || parameter.StartsWith("gclid=", StringComparison.OrdinalIgnoreCase)
        || parameter.StartsWith("oc=", StringComparison.OrdinalIgnoreCase);
}
