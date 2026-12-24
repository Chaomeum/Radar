using System.Globalization;
using AngleSharp.Html.Parser;
using Microsoft.Extensions.Logging;
using Radar.Contracts;

namespace Radar.Sources.Sanctions;

/// <summary>A list published as a table of a public web page (the State Department terrorist organizations pages): one table, one name column.</summary>
/// <remarks>Settings: <c>listUrl</c>, <c>tableIndex</c>, <c>nameColumn</c> and <c>dateColumn</c> (column positions, from zero), besides those of <see cref="SanctionsListScraper"/>.</remarks>
public sealed class HtmlTableListScraper(
    string code,
    string listName,
    string defaultListUrl,
    int defaultTableIndex,
    IHttpClientFactory httpClientFactory,
    TimeProvider timeProvider,
    ILogger logger)
    : SanctionsListScraper(code, listName, httpClientFactory, timeProvider, logger)
{
    protected override async Task<SanctionsList> LoadAsync(HttpClient client, SourceSettings settings, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var listUrl = new Uri(settings.GetString("listUrl", defaultListUrl));
        var response = await SourceHttp.GetTextAsync(client, listUrl, ListName, cancellationToken);
        var entries = Parse(() => ParseTable(
            response.Content,
            SourceCode,
            listUrl.ToString(),
            settings.GetInt("tableIndex", defaultTableIndex),
            settings.GetInt("nameColumn", 1),
            settings.GetInt("dateColumn", 0)));
        return BuildList(listUrl.ToString(), response.LastModified, entries);
    }

    /// <summary>Reads the entries of one table of a page; the text after <c>aka</c> are aliases.</summary>
    public static IReadOnlyCollection<SanctionsEntry> ParseTable(string html, string listCode, string detailsUrl, int tableIndex, int nameColumn, int dateColumn)
    {
        ArgumentNullException.ThrowIfNull(html);

        var document = new HtmlParser().ParseDocument(html);
        var table = document.QuerySelectorAll("table").ElementAtOrDefault(tableIndex)
            ?? throw new SourceException(SearchErrorCodes.ParseError, "The expected table was not found in the page.", retryable: true);
        var entries = new List<SanctionsEntry>();
        foreach (var row in table.QuerySelectorAll("tr"))
        {
            var cells = row.QuerySelectorAll("td").Select(cell => cell.TextContent.Trim()).ToArray();
            if (cells.Length <= nameColumn || cells[nameColumn].Length == 0)
            {
                continue;
            }

            var parts = cells[nameColumn].Split(" aka ", 2, StringSplitOptions.TrimEntries);
            var date = dateColumn < cells.Length
                && DateTime.TryParse(cells[dateColumn], CultureInfo.GetCultureInfo("en-US"), DateTimeStyles.None, out var parsed)
                ? DateOnly.FromDateTime(parsed)
                : (DateOnly?)null;
            entries.Add(new SanctionsEntry
            {
                ListCode = listCode,
                EntryId = $"{listCode}-{entries.Count + 1}",
                PrimaryName = parts[0],
                Kind = SanctionsEntryKind.Entity,
                Aliases = parts.Length > 1 ? [.. parts[1].Split([';', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)] : [],
                ListedOn = date,
                DetailsUrl = detailsUrl,
            });
        }

        if (entries.Count == 0)
        {
            throw new SourceException(SearchErrorCodes.ParseError, "The table of the page had no entries.", retryable: true);
        }

        return entries;
    }
}
