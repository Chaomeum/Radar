using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Radar.Contracts;
using Radar.Sources.Peru;

namespace Radar.Sources.Sanctions;

/// <summary>Vendata (Venezuela): database of international sanctions on people and companies linked to the Venezuelan government, published as a workbook.</summary>
/// <remarks>Settings: <c>pageUrl</c> (page that links the current workbook) and <c>workbookUrl</c> (fixed link, skips the page), besides those of <see cref="SanctionsListScraper"/>.</remarks>
public sealed partial class VendataScraper(IHttpClientFactory httpClientFactory, TimeProvider timeProvider, ILogger<VendataScraper> logger)
    : SanctionsListScraper(Code, "Vendata - Sanctioned people and companies (Venezuela)", httpClientFactory, timeProvider, logger)
{
    public const string Code = "VENDATA";
    public const string DefaultPageUrl = "https://vendata.org/site/sanciones-y-sancionados-2008-2018/";

    [GeneratedRegex("href=\"(?<url>[^\"]+\\.xlsx)\"", RegexOptions.IgnoreCase)]
    private static partial Regex WorkbookLink();

    protected override async Task<SanctionsList> LoadAsync(HttpClient client, SourceSettings settings, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var pageUrl = new Uri(settings.GetString("pageUrl", DefaultPageUrl));
        var workbookUrl = settings.GetString("workbookUrl", string.Empty);
        if (workbookUrl.Length == 0)
        {
            var page = await SourceHttp.GetTextAsync(client, pageUrl, ListName, cancellationToken);
            workbookUrl = WorkbookLink().Match(page.Content) is { Success: true } link
                ? link.Groups["url"].Value
                : throw new SourceException(SearchErrorCodes.ParseError, "The Vendata page no longer links its workbook.", retryable: false);
        }

        var (content, modified) = await SourceHttp.GetBytesAsync(client, new Uri(pageUrl, workbookUrl), ListName, cancellationToken);
        var entries = Parse(() => ParseWorkbook(content, pageUrl.ToString()));
        return BuildList(pageUrl.ToString(), modified, entries);
    }

    /// <summary>Reads the people (first sheet) and the companies (second sheet) of the workbook.</summary>
    public static IReadOnlyCollection<SanctionsEntry> ParseWorkbook(byte[] workbook, string detailsUrl)
    {
        ArgumentNullException.ThrowIfNull(workbook);

        var entries = new List<SanctionsEntry>();
        // Sheet 1, people. Columns: ID, date, name, profile, civil/military, nationality, times, sanctioning country, reason, scope, source.
        foreach (var row in XlsxReader.ReadSheet(workbook, 1).Skip(1))
        {
            Add(entries, Entry(row, SanctionsEntryKind.Individual, Cell(row, 3), Cell(row, 7), Cell(row, 8), Cell(row, 10), detailsUrl, entries.Count));
        }

        // Sheet 2, companies. Columns: number, date, company, location, sanctioning country, reason, sanction, source.
        foreach (var row in XlsxReader.ReadSheet(workbook, 2).Skip(1))
        {
            Add(entries, Entry(row, SanctionsEntryKind.Entity, Cell(row, 3), Cell(row, 4), Cell(row, 5), Cell(row, 7), detailsUrl, entries.Count));
        }

        return entries.Count == 0
            ? throw new SourceException(SearchErrorCodes.ParseError, "The Vendata workbook arrived empty or in an unknown format.", retryable: true)
            : entries;
    }

    private static void Add(List<SanctionsEntry> entries, SanctionsEntry? entry)
    {
        if (entry is not null)
        {
            entries.Add(entry);
        }
    }

    private static SanctionsEntry? Entry(IReadOnlyList<string> row, SanctionsEntryKind kind, string? profile, string? country, string? reason, string? source, string detailsUrl, int index)
    {
        var name = Cell(row, 2);
        if (name is null)
        {
            return null;
        }

        return new SanctionsEntry
        {
            ListCode = Code,
            EntryId = $"{Code}-{index + 1}",
            PrimaryName = name,
            Kind = kind,
            Programs = reason is null ? [] : [reason],
            Remarks = string.Join(" | ", new[] { profile, country is null ? null : $"Sanctioned by / location: {country}" }.Where(part => part is not null)) is { Length: > 0 } remarks ? remarks : null,
            ListedOn = XlsxReader.ToDate(Cell(row, 1)),
            DetailsUrl = source ?? detailsUrl,
        };
    }

    private static string? Cell(IReadOnlyList<string> row, int column) =>
        column < row.Count && !string.IsNullOrWhiteSpace(row[column]) ? row[column].Trim() : null;
}
