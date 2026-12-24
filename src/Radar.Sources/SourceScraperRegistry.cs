using System.Diagnostics.CodeAnalysis;

namespace Radar.Sources;

/// <summary>The C# scrapers of this process, by source code (case-insensitive).</summary>
public sealed class SourceScraperRegistry
{
    private readonly Dictionary<string, ISourceScraper> _scrapers = new(StringComparer.OrdinalIgnoreCase);

    public SourceScraperRegistry(IEnumerable<ISourceScraper> scrapers)
    {
        ArgumentNullException.ThrowIfNull(scrapers);
        foreach (var scraper in scrapers)
        {
            if (!_scrapers.TryAdd(scraper.SourceCode, scraper))
            {
                throw new InvalidOperationException($"There are two scrapers for source {scraper.SourceCode}.");
            }
        }
    }

    public IReadOnlyCollection<string> Codes => _scrapers.Keys;

    public bool TryGet(string sourceCode, [NotNullWhen(true)] out ISourceScraper? scraper) =>
        _scrapers.TryGetValue(sourceCode, out scraper);
}
