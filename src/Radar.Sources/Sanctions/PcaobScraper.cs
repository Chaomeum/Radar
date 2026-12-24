using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Radar.Contracts;
using Radar.Sources.Matching;

namespace Radar.Sources.Sanctions;

/// <summary>PCAOB disciplinary orders: searches the public HawkSearch index the PCAOB site itself queries and matches the respondents named in each order.</summary>
/// <remarks>Settings: <c>pageUrl</c> (page that publishes the index name), <c>searchUrl</c>, <c>minScore</c> (85) and <c>maxMatches</c> (10).</remarks>
public sealed partial class PcaobScraper(IHttpClientFactory httpClientFactory, TimeProvider timeProvider) : ISourceScraper
{
    public const string Code = "PCAOB";
    public const string DefaultPageUrl = "https://pcaobus.org/oversight/enforcement/settled-disciplinary-orders";
    public const string DefaultSearchUrl = "https://pcaob.searchapi-na.hawksearch.com/api/v2/search/";
    private const string CustomUrl = "/oversight/enforcement/settled-disciplinary-orders";

    public string SourceCode => Code;

    [GeneratedRegex("data-index-name=\"(?<index>[^\"]+)\"")]
    private static partial Regex IndexInPage();

    [GeneratedRegex("(?<guid>[0-9a-f]{32})")]
    private static partial Regex ClientGuidInPage();

    [GeneratedRegex(@",?\s+(CPA|Esq\.?|Jr\.?|Sr\.?)$", RegexOptions.IgnoreCase)]
    private static partial Regex Suffix();

    public async Task<SourceScrapeResult> SearchAsync(SourceQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        var settings = query.Settings;
        var subject = query.Subject;
        var minScore = (double)Math.Clamp(settings.GetDecimal("minScore", 85), 50, 100);
        var maxMatches = Math.Clamp(settings.GetInt("maxMatches", 10), 1, 50);
        var client = httpClientFactory.CreateClient(SourceHttp.ClientName);
        var page = await SourceHttp.GetTextAsync(client, new Uri(settings.GetString("pageUrl", DefaultPageUrl)), "PCAOB", cancellationToken);
        var (index, guid) = ReadIndex(page.Content);

        var body = JsonSerializer.Serialize(new { CustomUrl, FacetSelections = new { }, IndexName = index, ClientGuid = guid, Keyword = subject.Name, MaxPerPage = 96 });
        using var request = new HttpRequestMessage(HttpMethod.Post, settings.GetString("searchUrl", DefaultSearchUrl))
        {
            Content = new StringContent(body, Encoding.UTF8, new MediaTypeHeaderValue("application/json")),
        };
        var json = await SourceHttp.SendTextAsync(client, request, "PCAOB", cancellationToken);

        var normalized = NormalizedName.For(subject.Name, subject.Type);
        var matches = Parse(json)
            .Select(order => (Order: order, Score: BestScore(subject, normalized, order.Title)))
            .Where(hit => hit.Score >= minScore)
            .OrderByDescending(hit => hit.Score)
            .Take(maxMatches)
            .ToList();

        var report = new EvidenceReport("Search record - PCAOB disciplinary orders", timeProvider.GetUtcNow())
            .Fields("Search", new Dictionary<string, string?> { ["Index"] = index, ["Name"] = subject.Name })
            .Table(
                "Matching orders",
                ["Respondents", "Date", "Score"],
                matches.Select(m => (IReadOnlyList<string?>)[m.Order.Title, m.Order.EffectiveDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), m.Score.ToString("0.#", CultureInfo.InvariantCulture)]),
                "No matches were found.");
        return new SourceScrapeResult
        {
            HasMatches = matches.Count > 0,
            MatchCount = matches.Count,
            Summary = matches.Count == 0 ? "No PCAOB disciplinary orders name the subject." : $"{matches.Count} PCAOB disciplinary order(s). Main one: {matches[0].Order.Title}.",
            PayloadSchemaVersion = 1,
            Payload = SourceScrapeResult.ToPayload(new PcaobPayload(subject.Name, matches.Count)),
            Findings =
            [
                .. matches.Select(m => new FindingMessage
                {
                    FindingType = FindingTypes.Sanction,
                    RiskCategory = "SanctionsLists",
                    Severity = m.Score >= 95 ? Severities.High : Severities.Medium,
                    ClassifierVersion = "name-match-v2",
                    Relevance = Math.Round((decimal)m.Score / 100m, 3),
                    MatchedName = m.Order.Title,
                    Score = (decimal)m.Score,
                    EventDate = m.Order.EffectiveDate,
                    Description = $"PCAOB disciplinary order: {m.Order.Title}. {m.Order.Description}".Trim(),
                    Url = m.Order.DocumentUrl ?? DefaultPageUrl,
                }),
            ],
            Evidences = [new CapturedEvidence(EvidenceKinds.Html, report.ToBytes())],
        };
    }

    /// <summary>Reads the name of the search index and the client guid that the order list page publishes.</summary>
    public static (string Index, string Guid) ReadIndex(string html)
    {
        ArgumentNullException.ThrowIfNull(html);

        var index = IndexInPage().Match(html);
        var guid = ClientGuidInPage().Match(html[Math.Max(0, html.IndexOf("hawksearch", StringComparison.OrdinalIgnoreCase))..]);
        return index.Success && guid.Success
            ? (index.Groups["index"].Value, guid.Groups["guid"].Value)
            : throw new SourceException(SearchErrorCodes.ParseError, "The PCAOB page no longer publishes its search index.", retryable: false);
    }

    /// <summary>Reads the orders of a HawkSearch response.</summary>
    public static IReadOnlyList<PcaobOrder> Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);

        using var document = JsonDocument.Parse(json);
        var orders = new List<PcaobOrder>();
        if (!document.RootElement.TryGetProperty("Results", out var results))
        {
            return orders;
        }

        foreach (var result in results.EnumerateArray())
        {
            var fields = result.GetProperty("Document");
            var title = First(fields, "title");
            if (title is null)
            {
                continue;
            }

            orders.Add(new PcaobOrder(
                title,
                First(fields, "description"),
                DateTimeOffset.TryParse(First(fields, "effectivedate"), CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? DateOnly.FromDateTime(date.Date) : null,
                DocumentUrl(First(fields, "enforcementorderdocument"))));
        }

        return orders;
    }

    private static double BestScore(SubjectDescriptor subject, NormalizedName normalized, string title) =>
        title.Split([", and ", " and ", ", "], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(part => Suffix().Replace(part, string.Empty))
            .Append(title)
            .Max(part => NameSimilarity.Score(normalized, NormalizedName.For(part, subject.Type)));

    private static string? First(JsonElement fields, string property) =>
        fields.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.Array && value.GetArrayLength() > 0
            ? value[0].GetString()
            : null;

    private static string? DocumentUrl(string? embedded)
    {
        if (embedded is null)
        {
            return null;
        }

        using var document = JsonDocument.Parse(embedded);
        return document.RootElement.TryGetProperty("mediaUrl", out var url) ? url.GetString() : null;
    }
}
