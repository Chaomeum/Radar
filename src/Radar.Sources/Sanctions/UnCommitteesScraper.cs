using System.Xml;
using Microsoft.Extensions.Logging;
using Radar.Contracts;

namespace Radar.Sources.Sanctions;

/// <summary>UN Security Council sanctions by committee: the committee regimes of the consolidated list (the SBS "non consolidated" lists), kept under their own source so each committee shows as the programme.</summary>
/// <remarks>Settings: <c>listUrl</c> and <c>detailsUrl</c>, besides those of <see cref="SanctionsListScraper"/>.</remarks>
public sealed class UnCommitteesScraper(IHttpClientFactory httpClientFactory, TimeProvider timeProvider, ILogger<UnCommitteesScraper> logger)
    : SanctionsListScraper(Code, "UN Security Council - Sanctions committees", httpClientFactory, timeProvider, logger)
{
    public const string Code = "ONUNC";

    protected override async Task<SanctionsList> LoadAsync(HttpClient client, SourceSettings settings, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var listUrl = new Uri(settings.GetString("listUrl", UnScraper.DefaultListUrl));
        var response = await SourceHttp.GetTextAsync(client, listUrl, ListName, cancellationToken);
        UnListParser.Result parsed;
        try
        {
            parsed = UnListParser.Parse(response.Content, settings.GetString("detailsUrl", UnScraper.DefaultDetailsUrl));
        }
        catch (XmlException exception)
        {
            throw new SourceException(SearchErrorCodes.ParseError, $"The UN list is not valid XML: {exception.Message}", retryable: true, exception);
        }

        var entries = parsed.Entries.Where(entry => entry.Programs.Count > 0).Select(entry => entry with { ListCode = Code }).ToList();
        if (entries.Count == 0)
        {
            throw new SourceException(SearchErrorCodes.ParseError, "The UN list arrived empty or in an unknown format.", retryable: true);
        }

        return BuildList(listUrl.ToString(), parsed.GeneratedAt ?? response.LastModified, entries);
    }
}
