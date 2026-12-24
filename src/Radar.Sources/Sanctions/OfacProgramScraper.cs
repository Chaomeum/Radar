using Microsoft.Extensions.Logging;
using Radar.Contracts;

namespace Radar.Sources.Sanctions;

/// <summary>A slice of the OFAC SDN list: the entries listed under given sanctions programmes (for example the terrorism designations of the State Department).</summary>
/// <remarks>Settings: <c>programs</c> (comma-separated, overrides the default of the source), <c>sdnUrl</c> and <c>altUrl</c>, besides those of <see cref="SanctionsListScraper"/>.</remarks>
public sealed class OfacProgramScraper(
    string code,
    string listName,
    IReadOnlyList<string> defaultPrograms,
    IHttpClientFactory httpClientFactory,
    TimeProvider timeProvider,
    ILogger logger)
    : SanctionsListScraper(code, listName, httpClientFactory, timeProvider, logger)
{
    protected override async Task<SanctionsList> LoadAsync(HttpClient client, SourceSettings settings, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var sdnUrl = new Uri(settings.GetString("sdnUrl", OfacScraper.DefaultSdnUrl));
        var altUrl = new Uri(settings.GetString("altUrl", OfacScraper.DefaultAltUrl));
        var sdnTask = SourceHttp.GetTextAsync(client, sdnUrl, ListName, cancellationToken);
        var altTask = SourceHttp.GetTextAsync(client, altUrl, ListName, cancellationToken);
        await Task.WhenAll(sdnTask, altTask);

        var sdn = await sdnTask;
        var alt = await altTask;
        var all = OfacSdnParser.Parse(sdn.Content, alt.Content, OfacSdnParser.DefaultDetailsUrlTemplate);
        if (all.Count == 0)
        {
            throw new SourceException(SearchErrorCodes.ParseError, "The OFAC SDN list arrived empty or in an unknown format.", retryable: true);
        }

        var configured = settings.GetString("programs", string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var entries = FilterByPrograms(all, configured.Length > 0 ? configured : defaultPrograms);
        return BuildList(sdnUrl.ToString(), sdn.LastModified, entries);
    }

    /// <summary>Keeps the entries listed under at least one of the programmes.</summary>
    public static IReadOnlyCollection<SanctionsEntry> FilterByPrograms(IEnumerable<SanctionsEntry> entries, IReadOnlyCollection<string> programs)
    {
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(programs);

        return [.. entries.Where(entry => entry.Programs.Any(program => programs.Contains(program, StringComparer.OrdinalIgnoreCase)))];
    }
}
