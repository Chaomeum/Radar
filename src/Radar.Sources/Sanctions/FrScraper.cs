using Microsoft.Extensions.Logging;
using Radar.Contracts;

namespace Radar.Sources.Sanctions;

/// <summary>Liste Unique (national asset freeze register) of the French Treasury.</summary>
/// <remarks>Settings: <c>listUrl</c> and <c>detailsUrl</c>, besides those of <see cref="SanctionsListScraper"/>.</remarks>
public sealed class FrScraper(IHttpClientFactory httpClientFactory, TimeProvider timeProvider, ILogger<FrScraper> logger)
    : SanctionsListScraper(Code, "France – Liste Unique (Treasury)", httpClientFactory, timeProvider, logger)
{
    public const string Code = "FR";
    public const string DefaultListUrl = "https://gels-avoirs.dgtresor.gouv.fr/ApiPublic/api/v1/publication/derniere-publication-flux-json";
    public const string DefaultDetailsUrl = "https://gels-avoirs.dgtresor.gouv.fr/";

    protected override async Task<SanctionsList> LoadAsync(HttpClient client, SourceSettings settings, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var listUrl = new Uri(settings.GetString("listUrl", DefaultListUrl));
        var response = await SourceHttp.GetTextAsync(client, listUrl, ListName, cancellationToken);
        var parsed = Parse(() => FrListParser.Parse(response.Content, settings.GetString("detailsUrl", DefaultDetailsUrl)));
        return BuildList(listUrl.ToString(), parsed.PublishedAt ?? response.LastModified, parsed.Entries);
    }
}
