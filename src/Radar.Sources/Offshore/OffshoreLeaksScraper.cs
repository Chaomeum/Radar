using System.Globalization;
using System.Text;
using System.Text.Json;
using Radar.Contracts;
using Radar.Sources.Matching;

namespace Radar.Sources.Offshore;

/// <summary>ICIJ Offshore Leaks Database (Panama, Paradise, Pandora Papers…): entities, officers and intermediaries by name, through its reconciliation API.</summary>
/// <remarks>Settings: <c>endpoint</c>, <c>nodeUrl</c>, <c>minScore</c> (85) and <c>maxMatches</c> (25). Being in the database is not wrongdoing, so findings are Medium at most.</remarks>
public sealed class OffshoreLeaksScraper(IHttpClientFactory httpClientFactory, TimeProvider timeProvider) : ISourceScraper
{
    public const string Code = "ICIJ";
    public const string DefaultEndpoint = "https://offshoreleaks.icij.org/api/v1/reconcile";
    public const string DefaultNodeUrl = "https://offshoreleaks.icij.org/nodes/";
    private const string ListName = "ICIJ Offshore Leaks";
    private const double StrongScore = 95;
    private static readonly string[] NodeTypes = ["entity", "officer", "intermediary"];

    public string SourceCode => Code;

    public async Task<SourceScrapeResult> SearchAsync(SourceQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var settings = query.Settings;
        var subject = query.Subject;
        var endpoint = settings.GetString("endpoint", DefaultEndpoint);
        var nodeUrl = settings.GetString("nodeUrl", DefaultNodeUrl);
        var minScore = (double)Math.Clamp(settings.GetDecimal("minScore", 85), 50, 100);
        var maxMatches = Math.Clamp(settings.GetInt("maxMatches", 25), 1, 100);

        var queries = new Dictionary<string, object>();
        for (var index = 0; index < NodeTypes.Length; index++)
        {
            queries[$"q{index}"] = new { query = subject.Name, limit = 10, type = $"https://offshoreleaks.icij.org/schema/oldb/{NodeTypes[index]}" };
        }

        var client = httpClientFactory.CreateClient(SourceHttp.ClientName);
        string content;
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, endpoint)
            {
                Content = new FormUrlEncodedContent([new KeyValuePair<string, string>("queries", JsonSerializer.Serialize(queries))]),
            };
            using var response = await client.SendAsync(request, cancellationToken);
            SourceHttp.EnsureSuccess(response, ListName);
            content = await SourceHttp.ReadTextAsync(response.Content, ListName, cancellationToken);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new SourceException(SearchErrorCodes.SourceUnavailable, $"{ListName} did not respond in time.", retryable: true, exception);
        }
        catch (HttpRequestException exception)
        {
            throw SourceHttp.Unreachable(ListName, exception);
        }

        var target = NormalizedName.For(subject.Name, subject.Type);
        var found = new List<OffshoreMatch>();
        try
        {
            using var document = JsonDocument.Parse(content);
            foreach (var property in document.RootElement.EnumerateObject())
            {
                if (!property.Value.TryGetProperty("result", out var results) || results.ValueKind != JsonValueKind.Array)
                {
                    continue;
                }

                foreach (var item in results.EnumerateArray())
                {
                    var name = item.TryGetProperty("name", out var n) ? n.GetString() : null;
                    if (string.IsNullOrWhiteSpace(name))
                    {
                        continue;
                    }

                    var score = NameSimilarity.Score(target, NormalizedName.For(name, subject.Type));
                    if (score < minScore)
                    {
                        continue;
                    }

                    var id = item.TryGetProperty("id", out var i) ? i.ToString() : string.Empty;
                    var description = item.TryGetProperty("description", out var d) ? d.GetString() : null;
                    string? role = null;
                    if (item.TryGetProperty("types", out var t) && t.ValueKind == JsonValueKind.Array && t.GetArrayLength() > 0)
                    {
                        role = t[0].ValueKind == JsonValueKind.Object && t[0].TryGetProperty("name", out var tn) ? tn.GetString() : t[0].ToString();
                    }

                    found.Add(new OffshoreMatch(id, name.Trim(), role, description, score, $"{nodeUrl}{id}"));
                }
            }
        }
        catch (JsonException exception)
        {
            throw new SourceException(SearchErrorCodes.ParseError, $"{ListName} did not respond with valid JSON: {exception.Message}", retryable: true, exception);
        }

        var matches = found.GroupBy(m => m.Id).Select(g => g.First()).OrderByDescending(m => m.Score).Take(maxMatches).ToList();
        var payload = new OffshorePayload(ListName, endpoint, timeProvider.GetUtcNow(), NameNormalizer.Normalize(subject.Name, subject.Type), minScore, matches);
        var summary = matches.Count == 0
            ? $"No matches in {ListName}."
            : $"{(matches.Count == 1 ? "1 possible match" : $"{matches.Count} possible matches")} in {ListName}. Main one: {matches[0].Name} ({matches[0].Score.ToString("0.#", CultureInfo.InvariantCulture)}/100).";

        return new SourceScrapeResult
        {
            HasMatches = matches.Count > 0,
            MatchCount = matches.Count,
            Summary = summary,
            PayloadSchemaVersion = 1,
            Payload = SourceScrapeResult.ToPayload(payload),
            Findings = [.. matches.Select(ToFinding)],
            Evidences = [new CapturedEvidence(EvidenceKinds.Html, BuildReport(payload).ToBytes())],
        };
    }

    private static FindingMessage ToFinding(OffshoreMatch match)
    {
        var strong = match.Score >= StrongScore;
        var detail = new StringBuilder($"Appears in ICIJ Offshore Leaks: {match.Name}");
        if (match.Role is not null)
        {
            detail.Append(CultureInfo.InvariantCulture, $" ({match.Role})");
        }

        detail.Append(strong ? " – matching name" : " – possible namesake, verify with other data");
        if (match.Description is not null)
        {
            detail.Append(CultureInfo.InvariantCulture, $". {match.Description}");
        }

        return new FindingMessage
        {
            FindingType = FindingTypes.AdverseMedia,
            RiskCategory = "SanctionsLists",
            Severity = strong ? Severities.Medium : Severities.Low,
            ClassifierVersion = "name-match-v2",
            Relevance = Math.Round((decimal)match.Score / 100m, 3),
            MatchedName = match.Name,
            Score = (decimal)match.Score,
            Description = detail.ToString(),
            Url = match.Url,
        };
    }

    private EvidenceReport BuildReport(OffshorePayload payload) =>
        new EvidenceReport($"Search record – {ListName}", timeProvider.GetUtcNow())
            .Fields("Search", new Dictionary<string, string?>
            {
                ["Source"] = payload.Source,
                ["Endpoint"] = payload.Endpoint,
                ["Normalized name"] = payload.NormalizedName,
            })
            .Table(
                "Possible matches",
                ["Node", "Name", "Type", "Description", "Score", "Detail"],
                payload.Matches.Select(m => (IReadOnlyList<string?>)
                    [m.Id, m.Name, m.Role, m.Description, m.Score.ToString("0.#", CultureInfo.InvariantCulture), m.Url]),
                "No matches were found.");
}
