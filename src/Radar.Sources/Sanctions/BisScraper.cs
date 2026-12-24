using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Radar.Contracts;

namespace Radar.Sources.Sanctions;

/// <summary>Denied Persons List (DPL) of the US Bureau of Industry and Security.</summary>
/// <remarks>
/// The CSV file name carries the publication date, so the link is read from the DPL page. Settings: <c>pageUrl</c>,
/// <c>listUrl</c> (skips the page) and <c>detailsUrl</c>, besides those of <see cref="SanctionsListScraper"/>.
/// </remarks>
public sealed partial class BisScraper(IHttpClientFactory httpClientFactory, TimeProvider timeProvider, ILogger<BisScraper> logger)
    : SanctionsListScraper(Code, "BIS (US) – Denied Persons List", httpClientFactory, timeProvider, logger)
{
    public const string Code = "BIS";
    public const string DefaultPageUrl = "https://www.bis.gov/licensing/end-user-guidance/denied-persons-list-dpl";

    protected override async Task<SanctionsList> LoadAsync(HttpClient client, SourceSettings settings, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var pageUrl = settings.GetString("pageUrl", DefaultPageUrl);
        var listUrl = settings.GetString("listUrl", string.Empty);
        if (listUrl.Length == 0)
        {
            var page = await SourceHttp.GetTextAsync(client, new Uri(pageUrl), ListName, cancellationToken);
            listUrl = CsvLink().Match(page.Content) is { Success: true } link
                ? link.Value
                : throw new SourceException(SearchErrorCodes.ParseError, "The DPL page has no link to the CSV file.", retryable: true);
        }

        var response = await SourceHttp.GetTextAsync(client, new Uri(listUrl), ListName, cancellationToken);
        var entries = Parse(() => BisListParser.Parse(response.Content, pageUrl));
        return BuildList(listUrl, response.LastModified, entries);
    }

    [GeneratedRegex(@"https://[^""'\s\\]+/dpl_[^""'\s\\]*\.csv", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CsvLink();
}
