using System.Text.RegularExpressions;
using AngleSharp.Html.Parser;
using Microsoft.Extensions.Logging;
using Radar.Contracts;
using Radar.Sources.Browser;

namespace Radar.Sources.Sanctions;

/// <summary>
/// US State Department Terrorist Exclusion List (TEL). state.gov answers 403 to headless Chromium and to plain HTTP clients, so the page
/// is read with a visible browser; the designees (organizations with their a.k.a. / f.k.a. aliases) are then screened by name.
/// </summary>
/// <remarks>Settings: <c>listUrl</c> and <c>timeoutSeconds</c> besides those of <see cref="SanctionsListScraper"/>.</remarks>
public sealed partial class TelScraper(IBrowserProvider browserProvider, IHttpClientFactory httpClientFactory, TimeProvider timeProvider, ILogger<TelScraper> logger)
    : SanctionsListScraper(Code, "Terrorist Exclusion List (US State Department)", httpClientFactory, timeProvider, logger)
{
    public const string Code = "TEL";
    public const string DefaultListUrl = "https://www.state.gov/terrorist-exclusion-list/";

    [GeneratedRegex(@"(?:a\.k\.a\.|f\.k\.a\.)\s*(?<alias>[^;)]+)", RegexOptions.IgnoreCase)]
    private static partial Regex AliasPattern();

    [GeneratedRegex(@"\((?<acronym>[A-Z][A-Za-z\-]{1,12})\)")]
    private static partial Regex AcronymPattern();

    /// <summary>Reads the designees under the "Terrorist Exclusion List Designees" heading.</summary>
    public static IReadOnlyCollection<SanctionsEntry> ParseList(string html, string detailsUrl)
    {
        ArgumentNullException.ThrowIfNull(html);

        var document = new HtmlParser().ParseDocument(html);
        var heading = document.QuerySelectorAll("h2").FirstOrDefault(h => h.TextContent.Contains("Designees", StringComparison.OrdinalIgnoreCase));
        var items = heading?.NextElementSibling?.QuerySelectorAll("li")
            ?? throw new SourceException(SearchErrorCodes.ParseError, "The list of designees was not found in the TEL page.", retryable: true);

        var entries = new List<SanctionsEntry>();
        foreach (var item in items)
        {
            var text = string.Join(' ', item.TextContent.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            var open = text.IndexOf(" (", StringComparison.Ordinal);
            var name = (open > 0 ? text[..open] : text).Trim();
            if (name.Length == 0)
            {
                continue;
            }

            var aliases = AliasPattern().Matches(text).Select(m => m.Groups["alias"].Value.Trim())
                .Concat(AcronymPattern().Matches(text).Select(m => m.Groups["acronym"].Value))
                .Where(alias => alias.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            entries.Add(new SanctionsEntry
            {
                ListCode = Code,
                EntryId = $"{Code}-{entries.Count + 1}",
                PrimaryName = name,
                Kind = SanctionsEntryKind.Entity,
                Aliases = aliases,
                Programs = ["Terrorist Exclusion List"],
                DetailsUrl = detailsUrl,
            });
        }

        return entries;
    }

    protected override async Task<SanctionsList> LoadAsync(HttpClient client, SourceSettings settings, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var url = new Uri(settings.GetString("listUrl", DefaultListUrl));
        var html = await BrowserHtmlFetcher.GetHtmlAsync(browserProvider, url, ListName, headed: true, settings.GetInt("timeoutSeconds", 60), null, cancellationToken);
        return BuildList(url.ToString(), null, Parse(() => ParseList(html, url.ToString())));
    }
}
