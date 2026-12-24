using Microsoft.Extensions.Logging;
using Radar.Contracts;

namespace Radar.Sources.Sanctions;

/// <summary>One list of the U.S. Consolidated Screening List (Entity List, ITAR, SSI, ...), picked by the prefix of its name in the feed.</summary>
/// <remarks>Settings: <c>listUrl</c>, besides those of <see cref="SanctionsListScraper"/>.</remarks>
public sealed class CslScraper(string sourceCode, string listName, string sourcePrefix, CslFeed feed, IHttpClientFactory httpClientFactory, TimeProvider timeProvider, ILogger logger)
    : SanctionsListScraper(sourceCode, listName, httpClientFactory, timeProvider, logger)
{
    private readonly CslFeed _feed = feed;
    private readonly string _sourcePrefix = sourcePrefix;

    protected override async Task<SanctionsList> LoadAsync(HttpClient client, SourceSettings settings, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var url = settings.GetString("listUrl", CslFeed.DefaultUrl);
        var timeToLive = TimeSpan.FromHours(Math.Clamp(settings.GetInt("listCacheHours", 6), 1, 168));
        var data = await _feed.GetAsync(client, url, timeToLive, cancellationToken);
        var entries = data.EntriesBySource
            .Where(pair => pair.Key.StartsWith(_sourcePrefix, StringComparison.Ordinal))
            .SelectMany(pair => pair.Value)
            .Select(entry => entry with { ListCode = SourceCode })
            .ToList();
        if (entries.Count == 0)
        {
            throw new SourceException(SearchErrorCodes.ParseError, $"The US consolidated screening list has no records of {ListName}.", retryable: true);
        }

        return BuildList(url, data.PublishedAt, entries);
    }
}
