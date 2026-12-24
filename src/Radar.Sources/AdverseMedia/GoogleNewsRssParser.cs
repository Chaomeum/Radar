using System.Net;
using System.Xml;
using System.Xml.Linq;
using Radar.Contracts;

namespace Radar.Sources.AdverseMedia;

/// <summary>
/// Reads the RSS of a Google News search. The title comes as <c>Headline - Outlet</c>; the link is an opaque address of
/// Google (see <see cref="GoogleNewsUrlResolver"/>) and the description carries no excerpt, so it is left empty.
/// </summary>
public static class GoogleNewsRssParser
{
    private static readonly XmlReaderSettings ReaderSettings = new()
    {
        DtdProcessing = DtdProcessing.Prohibit,
        IgnoreComments = true,
        IgnoreProcessingInstructions = true,
    };

    public static IReadOnlyList<NewsArticle> Parse(string xml)
    {
        ArgumentNullException.ThrowIfNull(xml);

        XDocument document;
        try
        {
            using var reader = XmlReader.Create(new StringReader(xml), ReaderSettings);
            document = XDocument.Load(reader);
        }
        catch (XmlException exception)
        {
            throw new SourceException(SearchErrorCodes.ParseError, $"Google News did not return a valid RSS: {exception.Message}", retryable: false, exception);
        }

        var channel = document.Root is { Name.LocalName: "rss" } root ? root.Element("channel") : null;
        if (channel is null)
        {
            throw new SourceException(SearchErrorCodes.ParseError, "Google News did not return an RSS (rss/channel is missing).", retryable: false);
        }

        var articles = new List<NewsArticle>();
        foreach (var item in channel.Elements("item"))
        {
            var rawTitle = Clean(WebUtility.HtmlDecode(item.Element("title")?.Value));
            var link = item.Element("link")?.Value.Trim();
            if (rawTitle.Length == 0 || string.IsNullOrEmpty(link))
            {
                continue;
            }

            var source = item.Element("source");
            var outlet = Clean(source?.Value);
            var (title, titleOutlet) = SplitTitle(rawTitle, outlet);
            var outletUrl = source?.Attribute("url")?.Value.Trim();
            articles.Add(new NewsArticle
            {
                Title = title,
                Outlet = outlet.Length > 0 ? outlet : titleOutlet,
                OutletUrl = string.IsNullOrEmpty(outletUrl) ? null : outletUrl,
                Link = link,
                PublishedAt = BingNewsRssParser.ParseDate(item.Element("pubDate")?.Value),
                Providers = [NewsProviders.Google],
            });
        }

        return articles;
    }

    /// <summary>Splits <c>Headline - Outlet</c>; the suffix is removed only when it is the outlet (or, without one, after the last " - ").</summary>
    internal static (string Title, string? Outlet) SplitTitle(string title, string outlet)
    {
        const string separator = " - ";
        if (outlet.Length > 0 && title.EndsWith(separator + outlet, StringComparison.OrdinalIgnoreCase))
        {
            return (title[..^(separator.Length + outlet.Length)].TrimEnd(), outlet);
        }

        var index = title.LastIndexOf(separator, StringComparison.Ordinal);
        return outlet.Length == 0 && index > 0
            ? (title[..index].TrimEnd(), title[(index + separator.Length)..].Trim())
            : (title, null);
    }

    private static string Clean(string? text) =>
        string.IsNullOrWhiteSpace(text) ? string.Empty : string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}
