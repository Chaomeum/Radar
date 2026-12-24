namespace Radar.Sources;

/// <summary>Searches one subject in one source. Adding a source means a row in <c>sources</c> plus one implementation.</summary>
public interface ISourceScraper
{
    /// <summary>Code of the source in the <c>sources</c> catalog, e.g. <c>OFAC</c>.</summary>
    string SourceCode { get; }

    /// <summary>Runs the search. Known failures are thrown as <see cref="SourceException"/>.</summary>
    Task<SourceScrapeResult> SearchAsync(SourceQuery query, CancellationToken cancellationToken);
}
