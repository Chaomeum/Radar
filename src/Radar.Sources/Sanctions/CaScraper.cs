using Microsoft.Extensions.Logging;
using Radar.Contracts;

namespace Radar.Sources.Sanctions;

/// <summary>Consolidated Canadian Autonomous Sanctions List (SEMA, Global Affairs Canada).</summary>
/// <remarks>Settings: <c>listUrl</c> and <c>detailsUrl</c>, besides those of <see cref="SanctionsListScraper"/>.</remarks>
public sealed class CaScraper(IHttpClientFactory httpClientFactory, TimeProvider timeProvider, ILogger<CaScraper> logger)
    : SanctionsListScraper(Code, "Canada – Autonomous sanctions (SEMA)", httpClientFactory, timeProvider, logger)
{
    public const string Code = "CA";
    public const string DefaultListUrl = "https://www.international.gc.ca/world-monde/assets/office_docs/international_relations-relations_internationales/sanctions/sema-lmes.xml";
    public const string DefaultDetailsUrl = "https://www.international.gc.ca/world-monde/international_relations-relations_internationales/sanctions/consolidated-consolide.aspx?lang=eng";

    protected override async Task<SanctionsList> LoadAsync(HttpClient client, SourceSettings settings, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var listUrl = new Uri(settings.GetString("listUrl", DefaultListUrl));
        var response = await SourceHttp.GetTextAsync(client, listUrl, ListName, cancellationToken);
        var entries = Parse(() => CaListParser.Parse(response.Content, settings.GetString("detailsUrl", DefaultDetailsUrl)));
        return BuildList(listUrl.ToString(), response.LastModified, entries);
    }
}
