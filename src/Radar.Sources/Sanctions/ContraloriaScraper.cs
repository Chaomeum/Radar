using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Radar.Contracts;
using Radar.Sources.Peru;

namespace Radar.Sources.Sanctions;

/// <summary>Officials sanctioned by Peru's Comptroller General (valid, registered sanctions), from the XLSX it publishes on gob.pe. One instance per law.</summary>
/// <remarks>Settings: <c>pageUrl</c> (the stable gob.pe page whose link to the XLSX changes with every update) and <c>fileKey</c> (text the file name contains, e.g. <c>l29622</c>).</remarks>
public sealed partial class ContraloriaScraper(string code, string listName, string defaultFileKey, IHttpClientFactory httpClientFactory, TimeProvider timeProvider, ILogger<ContraloriaScraper> logger)
    : SanctionsListScraper(code, listName, httpClientFactory, timeProvider, logger)
{
    public const string Law29622Code = "CGRANTIGUA";
    public const string Law31288Code = "CGRVIGENTE";
    public const string DefaultPageUrl = "https://www.gob.pe/institucion/contraloria/informes-publicaciones/2706979-registro-de-sanciones-inscritas-y-vigentes";

    private const int Name = 2;
    private const int Dni = 3;
    private const int Infraction = 4;
    private const int Sanction = 8;
    private const int Term = 9;
    private const int Resolution = 10;
    private const int Start = 11;
    private const int End = 12;
    private const int Entity = 13;

    protected override async Task<SanctionsList> LoadAsync(HttpClient client, SourceSettings settings, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var pageUrl = settings.GetString("pageUrl", DefaultPageUrl);
        var fileKey = settings.GetString("fileKey", defaultFileKey);
        var page = await SourceHttp.GetTextAsync(client, new Uri(pageUrl), ListName, cancellationToken);
        var fileUrl = FindFileUrl(page.Content, fileKey)
            ?? throw new SourceException(SearchErrorCodes.ParseError, $"The file '{fileKey}' of {ListName} was not found on gob.pe.", retryable: true);
        var file = await SourceHttp.GetBytesAsync(client, new Uri(fileUrl), ListName, cancellationToken);
        var entries = Parse(() => ParseWorkbook(file.Content, SourceCode, pageUrl));
        return BuildList(fileUrl, file.LastModified, entries);
    }

    internal static string? FindFileUrl(string html, string fileKey)
    {
        ArgumentNullException.ThrowIfNull(html);
        foreach (Match match in SpreadsheetLink().Matches(html))
        {
            var url = System.Net.WebUtility.HtmlDecode(match.Groups["url"].Value);
            if (url.Contains(fileKey, StringComparison.OrdinalIgnoreCase))
            {
                return url.StartsWith("//", StringComparison.Ordinal) ? "https:" + url : url;
            }
        }

        return null;
    }

    internal static List<SanctionsEntry> ParseWorkbook(byte[] workbook, string listCode, string detailsUrl)
    {
        var entries = new List<SanctionsEntry>();
        foreach (var row in XlsxReader.ReadSheet(workbook, 1))
        {
            var dni = Cell(row, Dni);
            var name = Cell(row, Name);
            if (name.Length == 0 || !int.TryParse(Cell(row, 1), out var number) || dni.Length == 0)
            {
                continue;
            }

            var sanction = string.Join(" – ", new[] { Cell(row, Sanction), Cell(row, Term) }.Where(value => value.Length > 0));
            var started = XlsxReader.ToDate(Cell(row, Start));
            var ends = XlsxReader.ToDate(Cell(row, End)) is { } endDate ? endDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : Cell(row, End);
            var resolution = Cell(row, Resolution);
            entries.Add(new SanctionsEntry
            {
                ListCode = listCode,
                EntryId = $"{listCode}-{number}",
                PrimaryName = name,
                Kind = SanctionsEntryKind.Individual,
                Programs = [.. new[] { sanction, Cell(row, Infraction) }.Where(value => value.Length > 0)],
                Remarks = $"Entity: {Cell(row, Entity)}. Valid: {(started?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "n/a")} to {ends}.",
                Documents = [dni.PadLeft(8, '0')],
                ListedOn = started,
                ReferenceNumber = resolution.Length > 0 ? resolution : null,
                DetailsUrl = detailsUrl,
            });
        }

        return entries;
    }

    private static string Cell(IReadOnlyList<string> row, int index) =>
        index < row.Count ? Whitespace().Replace(row[index], " ").Trim() : string.Empty;

    [GeneratedRegex("""href="(?<url>[^"]+?\.xlsx[^"]*)""", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SpreadsheetLink();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
}
