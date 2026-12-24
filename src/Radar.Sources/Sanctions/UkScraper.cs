using Microsoft.Extensions.Logging;
using Radar.Contracts;

namespace Radar.Sources.Sanctions;

/// <summary>UK Sanctions List (the consolidated list of the FCDO and OFSI).</summary>
/// <remarks>Settings: <c>listUrl</c> and <c>detailsUrl</c>, besides those of <see cref="SanctionsListScraper"/>.</remarks>
public sealed class UkScraper(IHttpClientFactory httpClientFactory, TimeProvider timeProvider, ILogger<UkScraper> logger)
    : SanctionsListScraper(Code, "United Kingdom – Sanctions list (OFSI/FCDO)", httpClientFactory, timeProvider, logger)
{
    public const string Code = "UK";
    public const string DefaultListUrl = "https://sanctionslist.fcdo.gov.uk/docs/UK-Sanctions-List.xml";
    public const string DefaultDetailsUrl = "https://www.gov.uk/government/publications/the-uk-sanctions-list";

    protected override async Task<SanctionsList> LoadAsync(HttpClient client, SourceSettings settings, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var listUrl = new Uri(settings.GetString("listUrl", DefaultListUrl));
        var response = await SourceHttp.GetTextAsync(client, listUrl, ListName, cancellationToken);
        var parsed = Parse(() => UkListParser.Parse(response.Content, settings.GetString("detailsUrl", DefaultDetailsUrl)));
        return BuildList(listUrl.ToString(), parsed.GeneratedAt ?? response.LastModified, parsed.Entries);
    }
}
