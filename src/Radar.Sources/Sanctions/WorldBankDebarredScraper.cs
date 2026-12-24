using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Radar.Contracts;

namespace Radar.Sources.Sanctions;

/// <summary>World Bank list of debarred and sanctioned firms and individuals, read from the public API the World Bank site itself uses.</summary>
/// <remarks>Settings: <c>listUrl</c>, <c>detailsUrl</c> (the page of the list, where the key is read) and <c>apiKey</c> (optional; by default the public key the page of the list publishes is read from it), besides those of <see cref="SanctionsListScraper"/>.</remarks>
public sealed partial class WorldBankDebarredScraper(IHttpClientFactory httpClientFactory, TimeProvider timeProvider, ILogger<WorldBankDebarredScraper> logger)
    : SanctionsListScraper(Code, "World Bank - Debarred firms and individuals", httpClientFactory, timeProvider, logger)
{
    public const string Code = "WBDEBARRED";
    public const string DefaultListUrl = "https://apigwext.worldbank.org/dvsvc/v1.0/json/APPLICATION/ADOBE_EXPRNCE_MGR/FIRM/SANCTIONED_FIRM";
    public const string DefaultDetailsUrl = "https://www.worldbank.org/en/projects-operations/procurement/debarred-firms";

    /// <summary>The page of the list embeds, for its own browser code, the public key of the API (<c>var propApiKey = "..."</c>); it is not a secret.</summary>
    [GeneratedRegex("propApiKey\\s*=\\s*\"(?<key>[^\"]+)\"")]
    private static partial Regex ApiKeyInPage();

    protected override async Task<SanctionsList> LoadAsync(HttpClient client, SourceSettings settings, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var listUrl = new Uri(settings.GetString("listUrl", DefaultListUrl));
        var detailsUrl = settings.GetString("detailsUrl", DefaultDetailsUrl);
        var apiKey = settings.GetString("apiKey", string.Empty);
        if (apiKey.Length == 0)
        {
            var page = await SourceHttp.GetTextAsync(client, new Uri(detailsUrl), ListName, cancellationToken);
            apiKey = ApiKeyInPage().Match(page.Content) is { Success: true } found
                ? found.Groups["key"].Value
                : throw new SourceException(SearchErrorCodes.ParseError, "The World Bank page no longer publishes the key of its API.", retryable: false);
        }

        using var request = new HttpRequestMessage(HttpMethod.Get, listUrl);
        request.Headers.TryAddWithoutValidation("apikey", apiKey);
        var json = await SourceHttp.SendTextAsync(client, request, ListName, cancellationToken);
        var entries = Parse(() => ParseEntries(json));
        return BuildList(detailsUrl, null, entries);
    }

    /// <summary>Parses the JSON of the API into list entries.</summary>
    public static IReadOnlyCollection<SanctionsEntry> ParseEntries(string json)
    {
        ArgumentNullException.ThrowIfNull(json);

        using var document = JsonDocument.Parse(json);
        var rows = document.RootElement.GetProperty("response").GetProperty("ZPROCSUPP");
        var entries = new List<SanctionsEntry>();
        foreach (var row in rows.EnumerateArray())
        {
            var name = Text(row, "SUPP_NAME");
            if (name is null)
            {
                continue;
            }

            var until = Text(row, "DEBAR_TO_DATE");
            var reason = Text(row, "DEBAR_REASON");
            var remarks = string.Join(" | ", new[] { reason, until is null ? null : $"Debarred until {until}", Text(row, "SUPP_ELIG_STAT") }.Where(part => part is not null));
            entries.Add(new SanctionsEntry
            {
                ListCode = Code,
                EntryId = Text(row, "SUPP_ID") ?? name,
                PrimaryName = name,
                Kind = Text(row, "SUPP_TYPE_CODE") == "I" ? SanctionsEntryKind.Individual : SanctionsEntryKind.Entity,
                Programs = reason is null ? [] : [reason],
                Remarks = remarks.Length == 0 ? null : remarks,
                ListedOn = DateOnly.TryParseExact(Text(row, "DEBAR_FROM_DATE"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var from) ? from : null,
                Nationalities = Text(row, "COUNTRY_NAME") is { } country ? [country] : [],
                DetailsUrl = DefaultDetailsUrl,
            });
        }

        if (entries.Count == 0)
        {
            throw new SourceException(SearchErrorCodes.ParseError, "The World Bank list arrived empty or in an unknown format.", retryable: true);
        }

        return entries;
    }

    private static string? Text(JsonElement row, string property)
    {
        if (!row.TryGetProperty(property, out var value) || value.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        var text = value.ValueKind == JsonValueKind.String ? value.GetString() : value.ToString();
        return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    }
}
