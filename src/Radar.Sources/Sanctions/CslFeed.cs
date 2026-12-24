using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace Radar.Sources.Sanctions;

/// <summary>
/// The U.S. Consolidated Screening List (trade.gov), downloaded once and shared by every scraper that screens one of its lists.
/// The OFAC SDN and the BIS Denied Persons List have their own scrapers, so they are left out.
/// </summary>
public sealed class CslFeed(TimeProvider timeProvider, ILogger<CslFeed> logger) : IDisposable
{
    public const string DefaultUrl = "https://data.trade.gov/downloadable_consolidated_screening_list/v1/consolidated.json";

    private static readonly string[] SkippedPrefixes = ["Specially Designated Nationals", "Denied Persons List"];

    private readonly CachedValue<CslData> _data = new("Consolidated Screening List", timeProvider, logger);

    public Task<CslData> GetAsync(HttpClient client, string url, TimeSpan timeToLive, CancellationToken cancellationToken) =>
        _data.GetAsync(url, timeToLive, async token =>
        {
            var response = await SourceHttp.GetTextAsync(client, new Uri(url), "Consolidated Screening List", token);
            return Parse(response.Content);
        }, cancellationToken);

    public void Dispose() => _data.Dispose();

    public static CslData Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        var bySource = new Dictionary<string, List<SanctionsEntry>>(StringComparer.Ordinal);
        foreach (var item in root.GetProperty("results").EnumerateArray())
        {
            var source = item.TextOrNull("source");
            var name = item.TextOrNull("name");
            if (source is null || name is null || SkippedPrefixes.Any(prefix => source.StartsWith(prefix, StringComparison.Ordinal)))
            {
                continue;
            }

            if (!bySource.TryGetValue(source, out var list))
            {
                bySource[source] = list = [];
            }

            list.Add(ToEntry(item, source, name));
        }

        DateTimeOffset? published = null;
        if (root.TryGetProperty("sources_used", out var used) && used.ValueKind == JsonValueKind.Array)
        {
            published = used.EnumerateArray()
                .Select(value => DateTimeOffset.TryParse(value.TextOrNull("source_last_updated"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var date) ? date : (DateTimeOffset?)null)
                .Where(date => date is not null)
                .Max();
        }

        return new CslData(bySource.ToDictionary(pair => pair.Key, pair => (IReadOnlyList<SanctionsEntry>)pair.Value, StringComparer.Ordinal), published);
    }

    private static SanctionsEntry ToEntry(JsonElement item, string source, string name)
    {
        var type = item.TextOrNull("type");
        var kind = type switch
        {
            "Individual" => SanctionsEntryKind.Individual,
            "Vessel" => SanctionsEntryKind.Vessel,
            "Aircraft" => SanctionsEntryKind.Aircraft,
            "Entity" => SanctionsEntryKind.Entity,
            _ => BisListParser.LooksLikeCompany(name) ? SanctionsEntryKind.Entity : SanctionsEntryKind.Individual,
        };
        var documents = new List<string>();
        if (item.TryGetProperty("ids", out var ids) && ids.ValueKind == JsonValueKind.Array)
        {
            foreach (var id in ids.EnumerateArray())
            {
                if (SanctionsScreener.NormalizeDocument(id.TextOrNull("number")) is { } document && !documents.Contains(document))
                {
                    documents.Add(document);
                }
            }
        }

        var nationalities = Strings(item, "nationalities");
        if (item.TextOrNull("country") is { } country)
        {
            nationalities = [.. nationalities, country];
        }

        return new SanctionsEntry
        {
            ListCode = source,
            EntryId = item.TextOrNull("entity_number") ?? item.TextOrNull("id") ?? name,
            PrimaryName = name,
            Kind = kind,
            Aliases = Strings(item, "alt_names"),
            Programs = Strings(item, "programs"),
            Remarks = item.TextOrNull("remarks"),
            Documents = documents,
            ListedOn = DateOnly.TryParse(item.TextOrNull("start_date"), CultureInfo.InvariantCulture, out var start) ? start : null,
            ReferenceNumber = item.TextOrNull("federal_register_notice"),
            Nationalities = nationalities,
            DetailsUrl = item.TextOrNull("source_information_url") ?? item.TextOrNull("source_list_url"),
        };
    }
    private static List<string> Strings(JsonElement element, string property)
    {
        var result = new List<string>();
        if (element.TryGetProperty(property, out var array) && array.ValueKind == JsonValueKind.Array)
        {
            foreach (var value in array.EnumerateArray())
            {
                if (value.ValueKind == JsonValueKind.String && value.GetString()?.Trim() is { Length: > 0 } text)
                {
                    result.Add(text);
                }
            }
        }

        return result;
    }
}
