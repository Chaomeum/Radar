using System.Xml;
using Microsoft.Extensions.Logging;
using Radar.Contracts;

namespace Radar.Sources.Sanctions;

/// <summary>Consolidated sanctions list of the UN Security Council.</summary>
/// <remarks>Settings: <c>listUrl</c> and <c>detailsUrl</c>, besides those of <see cref="SanctionsListScraper"/>.</remarks>
public sealed class UnScraper(IHttpClientFactory httpClientFactory, TimeProvider timeProvider, ILogger<UnScraper> logger)
    : SanctionsListScraper(Code, "UN Security Council – Consolidated list", httpClientFactory, timeProvider, logger)
{
    public const string Code = "ONU";
    public const string DefaultListUrl = "https://scsanctions.un.org/resources/xml/en/consolidated.xml";
    public const string DefaultDetailsUrl = "https://main.un.org/securitycouncil/en/content/un-sc-consolidated-list";

    protected override async Task<SanctionsList> LoadAsync(HttpClient client, SourceSettings settings, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var listUrl = new Uri(settings.GetString("listUrl", DefaultListUrl));
        var response = await SourceHttp.GetTextAsync(client, listUrl, ListName, cancellationToken);

        UnListParser.Result parsed;
        try
        {
            parsed = UnListParser.Parse(response.Content, settings.GetString("detailsUrl", DefaultDetailsUrl));
        }
        catch (XmlException exception)
        {
            throw new SourceException(SearchErrorCodes.ParseError, $"The UN list is not valid XML: {exception.Message}", retryable: true, exception);
        }

        if (parsed.Entries.Count == 0)
        {
            throw new SourceException(SearchErrorCodes.ParseError, "The UN list arrived empty or in an unknown format.", retryable: true);
        }

        return SanctionsList.Build(SourceCode, ListName, listUrl.ToString(), parsed.GeneratedAt ?? response.LastModified, TimeProvider.GetUtcNow(), parsed.Entries);
    }
}
