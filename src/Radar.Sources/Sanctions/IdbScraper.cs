using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Radar.Contracts;

namespace Radar.Sources.Sanctions;

/// <summary>Firms and individuals sanctioned by the Inter-American Development Bank, from its open-data portal (CKAN datastore).</summary>
/// <remarks>Settings: <c>datastoreUrl</c> (full search URL with <c>resource_id</c> and a <c>limit</c> above the row count) and <c>detailsUrl</c>.</remarks>
public sealed class IdbScraper(IHttpClientFactory httpClientFactory, TimeProvider timeProvider, ILogger<IdbScraper> logger)
    : SanctionsListScraper(Code, "IDB – Sanctioned firms and individuals", httpClientFactory, timeProvider, logger)
{
    public const string Code = "IDB";
    public const string DefaultUrl = "https://data.iadb.org/api/3/action/datastore_search?resource_id=cd0bd9ac-18c6-44bc-8592-9be468c2efd9&limit=5000";
    public const string DefaultDetailsUrl = "https://www.iadb.org/en/who-we-are/transparency/sanctions-system";

    protected override async Task<SanctionsList> LoadAsync(HttpClient client, SourceSettings settings, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var url = settings.GetString("datastoreUrl", DefaultUrl);
        var detailsUrl = settings.GetString("detailsUrl", DefaultDetailsUrl);
        var response = await SourceHttp.GetTextAsync(client, new Uri(url), ListName, cancellationToken);
        var entries = Parse(() => ParseRecords(response.Content, detailsUrl));
        return BuildList(url, response.LastModified, entries);
    }

    internal static List<SanctionsEntry> ParseRecords(string json, string detailsUrl)
    {
        using var document = JsonDocument.Parse(json);
        var entries = new List<SanctionsEntry>();
        foreach (var record in document.RootElement.GetProperty("result").GetProperty("records").EnumerateArray())
        {
            var name = record.ScalarTextOrNull("Title");
            if (name is null)
            {
                continue;
            }

            var other = record.ScalarTextOrNull("Other Name");
            var kind = string.Equals(record.ScalarTextOrNull("Entity"), "Individual", StringComparison.OrdinalIgnoreCase)
                ? SanctionsEntryKind.Individual
                : SanctionsEntryKind.Entity;
            var practice = record.ScalarTextOrNull("Prohibited Practice");
            var type = record.ScalarTextOrNull("Tipo de sancion del BID");
            var until = record.ScalarTextOrNull("To");
            var nationality = record.ScalarTextOrNull("Nationality");
            entries.Add(new SanctionsEntry
            {
                ListCode = Code,
                EntryId = record.ScalarTextOrNull("_id") ?? $"{entries.Count + 1}",
                PrimaryName = name,
                Kind = kind,
                Aliases = other is not null && !other.Equals("Sanctions Committee", StringComparison.OrdinalIgnoreCase) ? [other] : [],
                Programs = [string.Join(" – ", new[] { type, practice }.Where(value => value is not null))],
                Remarks = until is null ? null : $"Valid until: {until}",
                ListedOn = DateOnly.TryParse(record.ScalarTextOrNull("From") is { Length: >= 10 } from ? from[..10] : null, CultureInfo.InvariantCulture, out var date) ? date : null,
                Nationalities = nationality is null ? [] : [nationality],
                DetailsUrl = detailsUrl,
            });
        }

        return entries;
    }
}
