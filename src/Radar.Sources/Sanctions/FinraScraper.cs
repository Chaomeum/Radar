using System.Globalization;
using System.Text.Json;
using Radar.Contracts;
using Radar.Sources.Matching;

namespace Radar.Sources.Sanctions;

/// <summary>FINRA BrokerCheck: firms and brokers of the public search API that carry disciplinary disclosures.</summary>
/// <remarks>Settings: <c>endpoint</c> (base URL of the search API), <c>minScore</c> (85) and <c>maxMatches</c> (10).</remarks>
public sealed class FinraScraper(IHttpClientFactory httpClientFactory, TimeProvider timeProvider) : ISourceScraper
{
    public const string Code = "FINRA";
    public const string DefaultEndpoint = "https://api.brokercheck.finra.org/search";
    public const string DetailsUrl = "https://brokercheck.finra.org/";

    public string SourceCode => Code;

    public async Task<SourceScrapeResult> SearchAsync(SourceQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        var settings = query.Settings;
        var subject = query.Subject;
        var endpoint = settings.GetString("endpoint", DefaultEndpoint);
        var minScore = (double)Math.Clamp(settings.GetDecimal("minScore", 85), 50, 100);
        var maxMatches = Math.Clamp(settings.GetInt("maxMatches", 10), 1, 50);
        var isPerson = subject.Type == SubjectType.Person;
        var kind = isPerson ? "individual" : "firm";
        var uri = new Uri($"{endpoint}/{kind}?query={Uri.EscapeDataString(subject.Name)}&hl=false&nrows=20&start=0&r=25&wt=json");
        var client = httpClientFactory.CreateClient(SourceHttp.ClientName);
        var response = await SourceHttp.GetTextAsync(client, uri, "FINRA BrokerCheck", cancellationToken);

        var matches = Parse(response.Content, isPerson)
            .Select(hit => (hit.Name, hit.Id, hit.HasDisclosures, Score: NameSimilarity.Score(NormalizedName.For(subject.Name, subject.Type), NormalizedName.For(hit.Name, subject.Type))))
            .Where(hit => hit.HasDisclosures && hit.Score >= minScore)
            .OrderByDescending(hit => hit.Score)
            .Take(maxMatches)
            .ToList();

        var report = new EvidenceReport("Search record - FINRA BrokerCheck", timeProvider.GetUtcNow())
            .Fields("Search", new Dictionary<string, string?> { ["Endpoint"] = uri.GetLeftPart(UriPartial.Path), ["Name"] = subject.Name })
            .Table(
                "Matches with disclosures",
                ["Name", "CRD", "Score"],
                matches.Select(m => (IReadOnlyList<string?>)[m.Name, m.Id, m.Score.ToString("0.#", CultureInfo.InvariantCulture)]),
                "No matches were found.");
        return new SourceScrapeResult
        {
            HasMatches = matches.Count > 0,
            MatchCount = matches.Count,
            Summary = matches.Count == 0 ? "No FINRA BrokerCheck matches with disclosures." : $"{matches.Count} FINRA BrokerCheck match(es) with disclosures. Main one: {matches[0].Name}.",
            PayloadSchemaVersion = 1,
            Payload = SourceScrapeResult.ToPayload(new FinraPayload(subject.Name, matches.Count)),
            Findings =
            [
                .. matches.Select(m => new FindingMessage
                {
                    FindingType = FindingTypes.Sanction,
                    RiskCategory = "SanctionsLists",
                    Severity = m.Score >= 95 ? Severities.Medium : Severities.Low,
                    ClassifierVersion = "name-match-v2",
                    Relevance = Math.Round((decimal)m.Score / 100m, 3),
                    MatchedName = m.Name,
                    Score = (decimal)m.Score,
                    Description = $"FINRA BrokerCheck: {m.Name} (CRD {m.Id}) has regulatory or disciplinary disclosures.",
                    Url = $"{DetailsUrl}{(isPerson ? "individual" : "firm")}/summary/{m.Id}",
                }),
            ],
            Evidences = [new CapturedEvidence(EvidenceKinds.Html, report.ToBytes())],
        };
    }

    /// <summary>Reads the hits of a BrokerCheck search response.</summary>
    public static IReadOnlyList<(string Name, string Id, bool HasDisclosures)> Parse(string json, bool individuals)
    {
        ArgumentNullException.ThrowIfNull(json);

        using var document = JsonDocument.Parse(json);
        var hits = new List<(string, string, bool)>();
        if (!document.RootElement.TryGetProperty("hits", out var outer) || !outer.TryGetProperty("hits", out var array))
        {
            return hits;
        }

        foreach (var hit in array.EnumerateArray())
        {
            var source = hit.GetProperty("_source");
            var name = individuals
                ? string.Join(' ', new[] { Text(source, "ind_firstname"), Text(source, "ind_middlename"), Text(source, "ind_lastname") }.Where(part => part is not null))
                : Text(source, "firm_name");
            if (string.IsNullOrWhiteSpace(name))
            {
                continue;
            }

            var disclosures = Text(source, individuals ? "ind_bc_disclosure_fl" : "firm_disclosure_fl") == "Y";
            hits.Add((name, Text(source, individuals ? "ind_source_id" : "firm_source_id") ?? string.Empty, disclosures));
        }

        return hits;
    }

    private static string? Text(JsonElement element, string property) =>
        element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
