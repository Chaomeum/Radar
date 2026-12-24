using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.Extensions.Logging;
using Radar.Contracts;

namespace Radar.Sources.Sanctions;

/// <summary>Enforcement releases of the US SEC (litigation releases, administrative proceedings and press releases): the parties are named in the title of each RSS item.</summary>
/// <remarks>With a keyword (the FCPA source) only the releases whose title or summary mention it are kept. Settings: <c>feeds</c> (comma-separated RSS URLs) and <c>userAgent</c> (the SEC requires an identified one), besides those of <see cref="SanctionsListScraper"/>.</remarks>
public sealed partial class SecEnforcementScraper(
    string code,
    string listName,
    string? keyword,
    IHttpClientFactory httpClientFactory,
    TimeProvider timeProvider,
    ILogger logger)
    : SanctionsListScraper(code, listName, httpClientFactory, timeProvider, logger)
{
    public const string EnforcementCode = "SECENF";
    public const string FcpaCode = "FCPA";
    public const string DefaultUserAgent = "Radar Integrity Diligence radar-support@ey.com";

    public static readonly IReadOnlyList<string> DefaultFeeds =
    [
        "https://www.sec.gov/enforcement-litigation/litigation-releases/rss",
        "https://www.sec.gov/enforcement-litigation/administrative-proceedings/rss",
        "https://www.sec.gov/news/pressreleases.rss",
    ];

    protected override async Task<SanctionsList> LoadAsync(HttpClient client, SourceSettings settings, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var configured = settings.GetString("feeds", string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var userAgent = settings.GetString("userAgent", DefaultUserAgent);
        var entries = new List<SanctionsEntry>();
        foreach (var feed in configured.Length > 0 ? configured : DefaultFeeds)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(feed));
            request.Headers.UserAgent.Clear();
            request.Headers.UserAgent.TryParseAdd(userAgent);
            var xml = await SourceHttp.SendTextAsync(client, request, ListName, cancellationToken);
            entries.AddRange(Parse(() => ParseFeed(xml, SourceCode, keyword)));
        }

        return BuildList("https://www.sec.gov/enforcement-litigation", null, entries);
    }

    /// <summary>Turns the items of one RSS feed into entries, one per party named in the title.</summary>
    public static IReadOnlyCollection<SanctionsEntry> ParseFeed(string xml, string listCode, string? keyword = null)
    {
        ArgumentNullException.ThrowIfNull(xml);

        var items = XDocument.Parse(xml).Descendants().Where(element => element.Name.LocalName == "item").ToList();
        var entries = new List<SanctionsEntry>();
        foreach (var item in items)
        {
            var title = Child(item, "title");
            var link = Child(item, "link");
            if (title is null || (keyword is not null && !$"{title} {Child(item, "description")}".Contains(keyword, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            var published = DateTimeOffset.TryParse(Child(item, "pubDate"), CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
                ? DateOnly.FromDateTime(date.UtcDateTime)
                : (DateOnly?)null;
            foreach (var party in SplitParties(title))
            {
                entries.Add(new SanctionsEntry
                {
                    ListCode = listCode,
                    EntryId = $"{link ?? title}#{party}",
                    PrimaryName = party,
                    Kind = LooksLikeCompany(party) ? SanctionsEntryKind.Entity : SanctionsEntryKind.Individual,
                    Remarks = title,
                    ListedOn = published,
                    DetailsUrl = link,
                });
            }
        }

        if (items.Count == 0)
        {
            throw new SourceException(SearchErrorCodes.ParseError, "The SEC feed had no items.", retryable: true);
        }

        return entries;
    }

    private static IEnumerable<string> SplitParties(string title) =>
        PartySeparator().Split(title).Select(part => part.Trim().TrimEnd('.', ',')).Where(part => part.Length > 2 && part.Length < 120);

    private static bool LooksLikeCompany(string name) => CompanyToken().IsMatch(name);

    private static string? Child(XElement item, string name)
    {
        var text = item.Elements().FirstOrDefault(element => element.Name.LocalName == name)?.Value.Trim();
        return string.IsNullOrEmpty(text) ? null : text;
    }

    [GeneratedRegex(@";|,?\s+and\s+|\s+et al\.?", RegexOptions.IgnoreCase)]
    private static partial Regex PartySeparator();

    [GeneratedRegex(@"\b(inc|llc|corp|corporation|ltd|limited|lp|llp|co|company|group|capital|holdings|partners|bank|fund|trust|management|advisors|financial|securities|plc|sa|ag)\b", RegexOptions.IgnoreCase)]
    private static partial Regex CompanyToken();
}
