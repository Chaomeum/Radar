using System.Globalization;
using Microsoft.Extensions.Logging;
using Radar.Contracts;

namespace Radar.Sources.Sanctions;

/// <summary>Administrative sanctioning procedures of the OEFA (Peru's environmental enforcement agency), from its open-data CSV.</summary>
/// <remarks>Settings: <c>listUrl</c> and <c>detailsUrl</c>, besides those of <see cref="SanctionsListScraper"/>. One entry per file number and company.</remarks>
public sealed class OefaScraper(IHttpClientFactory httpClientFactory, TimeProvider timeProvider, ILogger<OefaScraper> logger)
    : SanctionsListScraper(Code, "OEFA – Administrative sanction proceedings", httpClientFactory, timeProvider, logger)
{
    public const string Code = "OEFA";
    public const string DefaultUrl = "https://datosabiertos.oefa.gob.pe/rest/datastreams/294458/data.csv";
    public const string DefaultDetailsUrl = "https://datosabiertos.oefa.gob.pe/dataviews/262241/registros-actos-administrativos/";

    private const int FileNumber = 0;
    private const int Company = 1;
    private const int Sector = 2;
    private const int Infraction = 12;
    private const int Sanction = 13;
    private const int ResolutionNumber = 18;
    private const int ResolutionDate = 19;

    protected override async Task<SanctionsList> LoadAsync(HttpClient client, SourceSettings settings, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var url = settings.GetString("listUrl", DefaultUrl);
        var detailsUrl = settings.GetString("detailsUrl", DefaultDetailsUrl);
        var response = await SourceHttp.GetTextAsync(client, new Uri(url), ListName, cancellationToken);
        var entries = Parse(() => ParseCsv(response.Content, detailsUrl));
        return BuildList(url, response.LastModified, entries);
    }

    internal static List<SanctionsEntry> ParseCsv(string csv, string detailsUrl)
    {
        ArgumentNullException.ThrowIfNull(csv);
        var groups = new Dictionary<string, List<string[]>>(StringComparer.OrdinalIgnoreCase);
        var header = true;
        foreach (var row in CsvParser.Parse(csv.TrimStart('\uFEFF')))
        {
            if (header)
            {
                header = false;
                continue;
            }

            if (row.Length <= ResolutionDate || row[Company].Trim().Length == 0)
            {
                continue;
            }

            var key = $"{row[FileNumber].Trim()}|{row[Company].Trim()}";
            if (!groups.TryGetValue(key, out var rows))
            {
                groups[key] = rows = [];
            }

            rows.Add(row);
        }

        return [.. groups.Values.Select(rows =>
        {
            var first = rows[0];
            var name = first[Company].Trim();
            var programs = rows
                .Select(row => string.Join(" – ", new[] { row[Sanction].Trim(), row[Infraction].Trim() }.Where(value => value.Length > 0)))
                .Where(value => value.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            var date = rows
                .Select(row => DateOnly.TryParseExact(row[ResolutionDate].Trim(), "M/d/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed) ? parsed : (DateOnly?)null)
                .FirstOrDefault(value => value is not null);
            return new SanctionsEntry
            {
                ListCode = Code,
                EntryId = first[FileNumber].Trim(),
                PrimaryName = name,
                Kind = BisListParser.LooksLikeCompany(name) || name.Contains("S.A", StringComparison.OrdinalIgnoreCase) ? SanctionsEntryKind.Entity : SanctionsEntryKind.Individual,
                Programs = programs,
                Remarks = $"Sector: {first[Sector].Trim()}. Resolution {first[ResolutionNumber].Trim()}.",
                ListedOn = date,
                ReferenceNumber = first[ResolutionNumber].Trim() is { Length: > 0 } resolution ? resolution : null,
                DetailsUrl = detailsUrl,
            };
        })];
    }
}
