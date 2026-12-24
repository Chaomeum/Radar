using System.Globalization;
using System.Text.Json;
using Radar.Contracts;
using Radar.Sources.Matching;
using Radar.Sources.Web;

namespace Radar.Sources.Sanctions;

/// <summary>FBI Most Wanted: people wanted by the FBI, through its public API. Applies to persons only.</summary>
/// <remarks>Settings: <c>endpoint</c>, <c>minScore</c> (85) and <c>maxMatches</c> (25).</remarks>
public sealed class FbiScraper(IHttpClientFactory httpClientFactory, TimeProvider timeProvider) : ISourceScraper
{
    public const string Code = "FBI";
    public const string DefaultEndpoint = "https://api.fbi.gov/wanted/v1/list";
    private const string ListName = "FBI – Most Wanted";
    private const string MatchVersion = "name-match-v2";
    private const double StrongScore = 95;

    public string SourceCode => Code;

    public async Task<SourceScrapeResult> SearchAsync(SourceQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var settings = query.Settings;
        var subject = query.Subject;
        var endpoint = settings.GetString("endpoint", DefaultEndpoint);
        var minScore = (double)Math.Clamp(settings.GetDecimal("minScore", 85), 50, 100);
        var maxMatches = Math.Clamp(settings.GetInt("maxMatches", 25), 1, 100);

        var client = httpClientFactory.CreateClient(SourceHttp.ClientName);
        var normalizedSubject = NameNormalizer.Normalize(subject.Name, subject.Type);
        var target = NormalizedName.For(subject.Name, subject.Type);
        var candidates = new Dictionary<string, FbiMatch>();

        // The API matches the title as a phrase, so the full name and each word of it are tried to catch reordered names.
        var terms = new[] { subject.Name }
            .Concat(subject.Name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(word => word.Length >= 4).Take(3))
            .Distinct(StringComparer.OrdinalIgnoreCase);
        foreach (var term in terms)
        {
            var uri = new Uri($"{endpoint}?title={Uri.EscapeDataString(term)}&pageSize=50");
            var response = await SourceHttp.GetTextAsync(client, uri, ListName, cancellationToken);
            foreach (var item in Items(response.Content))
            {
                var title = item.TextOrNull("title");
                var url = item.TextOrNull("url");
                if (title is null || url is null || candidates.ContainsKey(url))
                {
                    continue;
                }

                var aliases = Strings(item, "aliases");
                var score = new[] { title }.Concat(aliases)
                    .Max(name => NameSimilarity.Score(target, NormalizedName.For(name, subject.Type)));
                if (score < minScore)
                {
                    continue;
                }

                candidates[url] = new FbiMatch(
                    title,
                    aliases,
                    Strings(item, "subjects"),
                    item.TextOrNull("caution") is { } caution ? StripTags(caution) : null,
                    item.TextOrNull("reward_text"),
                    Strings(item, "dates_of_birth_used"),
                    item.TextOrNull("status"),
                    Date(item, "publication"),
                    url,
                    score);
            }
        }

        var best = candidates.Values.OrderByDescending(m => m.Score).Take(maxMatches).ToList();
        var payload = new FbiPayload(ListName, endpoint, timeProvider.GetUtcNow(), normalizedSubject, minScore, best);
        var summary = best.Count == 0
            ? $"No matches in {ListName}."
            : $"{(best.Count == 1 ? "1 possible match" : $"{best.Count} possible matches")} in {ListName}. Main one: {best[0].Name} ({best[0].Score.ToString("0.#", CultureInfo.InvariantCulture)}/100).";

        return new SourceScrapeResult
        {
            HasMatches = best.Count > 0,
            MatchCount = best.Count,
            Summary = summary,
            PayloadSchemaVersion = 1,
            Payload = SourceScrapeResult.ToPayload(payload),
            Findings = [.. best.Select(ToFinding)],
            Evidences = [new CapturedEvidence(EvidenceKinds.Html, BuildReport(payload).ToBytes())],
        };
    }

    private static FindingMessage ToFinding(FbiMatch match)
    {
        var strong = match.Score >= StrongScore;
        var reason = strong ? "the name matches" : "possible namesake, verify with other data";
        var subjects = match.Subjects.Count == 0 ? string.Empty : $" Category: {string.Join(", ", match.Subjects)}.";
        var caution = match.Caution is null ? string.Empty : $" {(match.Caution.Length > 300 ? match.Caution[..300] + "…" : match.Caution)}";
        return new FindingMessage
        {
            FindingType = FindingTypes.Sanction,
            RiskCategory = "TerrorismOrganizedCrime",
            Severity = strong ? Severities.High : Severities.Low,
            ClassifierVersion = MatchVersion,
            Relevance = Math.Round((decimal)match.Score / 100m, 3),
            MatchedName = match.Name,
            Score = (decimal)match.Score,
            Description = $"FBI Most Wanted: {match.Name} – {reason}.{subjects}{caution}",
            EventDate = match.PublishedOn,
            Url = match.Url,
        };
    }

    private EvidenceReport BuildReport(FbiPayload payload) =>
        new EvidenceReport($"Search record – {ListName}", timeProvider.GetUtcNow())
            .Fields("Search", new Dictionary<string, string?>
            {
                ["Source"] = payload.Source,
                ["Endpoint"] = payload.Endpoint,
                ["Normalized name"] = payload.NormalizedName,
            })
            .Table(
                "Possible matches",
                ["Name", "Alias", "Category", "Birth", "Status", "Score", "Link"],
                payload.Matches.Select(m => (IReadOnlyList<string?>)
                [
                    m.Name,
                    string.Join("; ", m.Aliases),
                    string.Join(", ", m.Subjects),
                    string.Join("; ", m.BirthDates),
                    m.Status,
                    m.Score.ToString("0.#", CultureInfo.InvariantCulture),
                    m.Url,
                ]),
                "No matches were found.");

    private static List<JsonElement> Items(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement.TryGetProperty("items", out var items) && items.ValueKind == JsonValueKind.Array
                ? [.. items.EnumerateArray().Select(e => e.Clone())]
                : throw new SourceException(SearchErrorCodes.ParseError, "The FBI responded with an unexpected format.", retryable: true);
        }
        catch (JsonException exception)
        {
            throw new SourceException(SearchErrorCodes.ParseError, $"The FBI did not respond with valid JSON: {exception.Message}", retryable: true, exception);
        }
    }
    private static List<string> Strings(JsonElement item, string name) =>
        item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Array
            ? [.. value.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.String).Select(e => e.GetString()!.Trim()).Where(s => s.Length > 0)]
            : [];

    private static DateOnly? Date(JsonElement item, string name) =>
        item.TextOrNull(name) is { Length: >= 10 } text && DateOnly.TryParse(text.AsSpan(0, 10), CultureInfo.InvariantCulture, out var date) ? date : null;

    private static readonly char[] LineBreaks = ['\r', '\n'];

    private static string StripTags(string html) =>
        string.Join(' ', HtmlTextExtractor.ExtractText(html).Split(LineBreaks, StringSplitOptions.RemoveEmptyEntries));
}
