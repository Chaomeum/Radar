using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Radar.Contracts;

namespace Radar.Sources.AdverseMedia;

/// <summary>
/// Reads the RSS of a Bing News search (<c>rss/channel/item</c>). Each item carries the title, an excerpt, the date,
/// the outlet (<c>News:Source</c>) and a click link whose <c>url</c> parameter is the address of the article.
/// </summary>
public static partial class BingNewsRssParser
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
            throw new SourceException(SearchErrorCodes.ParseError, $"Bing News did not return a valid RSS: {exception.Message}", retryable: false, exception);
        }

        var channel = document.Root is { Name.LocalName: "rss" } root ? root.Element("channel") : null;
        if (channel is null)
        {
            throw new SourceException(SearchErrorCodes.ParseError, "Bing News did not return an RSS (rss/channel is missing).", retryable: false);
        }

        var articles = new List<NewsArticle>();
        foreach (var item in channel.Elements("item"))
        {
            var title = Clean(WebUtility.HtmlDecode(item.Element("title")?.Value));
            var link = item.Element("link")?.Value.Trim();
            if (title.Length == 0 || string.IsNullOrEmpty(link))
            {
                continue;
            }

            var outlet = Clean(item.Elements().FirstOrDefault(element => element.Name.LocalName == "Source")?.Value);
            var description = PlainText(item.Element("description")?.Value);
            articles.Add(new NewsArticle
            {
                Title = title,
                Outlet = outlet.Length == 0 ? null : outlet,
                Link = link,
                ResolvedUrl = ArticleUrl(link),
                PublishedAt = ParseDate(item.Element("pubDate")?.Value),
                Description = description.Length == 0 ? null : description,
            });
        }

        return articles;
    }

    /// <summary>The address of the article: the <c>url</c> parameter of the click link, when it is http or https.</summary>
    internal static string? ArticleUrl(string link)
    {
        if (!Uri.TryCreate(link, UriKind.Absolute, out var uri))
        {
            return null;
        }

        foreach (var parameter in uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var separator = parameter.IndexOf('=', StringComparison.Ordinal);
            if (separator <= 0 || !parameter.AsSpan(0, separator).Equals("url", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var value = WebUtility.UrlDecode(parameter[(separator + 1)..]);
            return Uri.TryCreate(value, UriKind.Absolute, out var article) && (article.Scheme == Uri.UriSchemeHttp || article.Scheme == Uri.UriSchemeHttps)
                ? article.AbsoluteUri
                : null;
        }

        return null;
    }

    /// <summary>RFC 1123 date, e.g. <c>Mon, 30 Nov 2026 02:03:00 GMT</c>.</summary>
    internal static DateTimeOffset? ParseDate(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var text = value.Trim();
        if (DateTimeOffset.TryParseExact(text, "r", CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out var exact))
        {
            return exact;
        }

        return DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var parsed)
            ? parsed
            : null;
    }

    private static string PlainText(string? html) =>
        string.IsNullOrWhiteSpace(html) ? string.Empty : Clean(WebUtility.HtmlDecode(AnyTag().Replace(html, " ")));

    private static string Clean(string? text) =>
        string.IsNullOrWhiteSpace(text) ? string.Empty : string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    [GeneratedRegex(@"<[^>]*>")]
    private static partial Regex AnyTag();
}
