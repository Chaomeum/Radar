using Microsoft.Extensions.Logging;
using Radar.Contracts;

namespace Radar.Sources.Sanctions;

/// <summary>EU terrorist list (Common Position 2001/931/CFSP): the entries of the EU financial sanctions files under the terrorism programme.</summary>
/// <remarks>Settings: <c>listUrl</c>, <c>detailsUrl</c> and <c>programme</c> (default <c>TERR</c>), besides those of <see cref="SanctionsListScraper"/>.</remarks>
public sealed class EuTerroristScraper(IHttpClientFactory httpClientFactory, TimeProvider timeProvider, ILogger<EuTerroristScraper> logger)
    : SanctionsListScraper(Code, "European Union – Terrorist list (CP 931)", httpClientFactory, timeProvider, logger)
{
    public const string Code = "UETERR";
    public const string DefaultProgramme = "TERR";

    protected override async Task<SanctionsList> LoadAsync(HttpClient client, SourceSettings settings, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var listUrl = new Uri(settings.GetString("listUrl", EuScraper.DefaultListUrl));
        var response = await SourceHttp.GetTextAsync(client, listUrl, ListName, cancellationToken);
        var parsed = Parse(() => EuListParser.Parse(response.Content, settings.GetString("detailsUrl", EuScraper.DefaultDetailsUrl)));
        var entries = FilterByProgramme(parsed.Entries, settings.GetString("programme", DefaultProgramme));
        return BuildList(listUrl.GetLeftPart(UriPartial.Path), parsed.GeneratedAt ?? response.LastModified, entries);
    }

    /// <summary>Keeps the entries listed under the given programme code.</summary>
    public static IReadOnlyCollection<SanctionsEntry> FilterByProgramme(IEnumerable<SanctionsEntry> entries, string programme)
    {
        ArgumentNullException.ThrowIfNull(entries);

        return [.. entries.Where(entry => entry.Programs.Contains(programme, StringComparer.OrdinalIgnoreCase))];
    }
}
