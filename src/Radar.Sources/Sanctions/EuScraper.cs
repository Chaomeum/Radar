using Microsoft.Extensions.Logging;
using Radar.Contracts;

namespace Radar.Sources.Sanctions;

/// <summary>Consolidated list of persons, groups and entities subject to EU financial sanctions.</summary>
/// <remarks>Settings: <c>listUrl</c> and <c>detailsUrl</c>, besides those of <see cref="SanctionsListScraper"/>.</remarks>
public sealed class EuScraper(IHttpClientFactory httpClientFactory, TimeProvider timeProvider, ILogger<EuScraper> logger)
    : SanctionsListScraper(Code, "European Union – Consolidated list of financial sanctions", httpClientFactory, timeProvider, logger)
{
    public const string Code = "UE";
    /// <summary>Public, documented access token of the EU consolidated list (not a secret).</summary>
    private const string PublicToken = "dG9rZW4tMjAxNw";
    public const string DefaultListUrl = "https://webgate.ec.europa.eu/fsd/fsf/public/files/xmlFullSanctionsList_1_1/content?token=" + PublicToken;
    public const string DefaultDetailsUrl = "https://www.sanctionsmap.eu/#/main";

    protected override async Task<SanctionsList> LoadAsync(HttpClient client, SourceSettings settings, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var listUrl = new Uri(settings.GetString("listUrl", DefaultListUrl));
        var response = await SourceHttp.GetTextAsync(client, listUrl, ListName, cancellationToken);
        var parsed = Parse(() => EuListParser.Parse(response.Content, settings.GetString("detailsUrl", DefaultDetailsUrl)));
        return BuildList(listUrl.GetLeftPart(UriPartial.Path), parsed.GeneratedAt ?? response.LastModified, parsed.Entries);
    }
}
