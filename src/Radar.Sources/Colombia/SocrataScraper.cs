using System.Globalization;
using System.Text.Json;
using Radar.Contracts;
using Radar.Sources.Matching;

namespace Radar.Sources.Colombia;

/// <summary>Live lookup against a Socrata sanctions dataset of datos.gov.co (SECOP II, SIC, SIRI, ...). One class, one <see cref="SocrataDataset"/> per source.</summary>
/// <remarks>Settings: <c>endpoint</c>, <c>detailsUrl</c>, <c>minScore</c> (85) and <c>maxMatches</c> (25).</remarks>
public sealed class SocrataScraper(SocrataDataset dataset, IHttpClientFactory httpClientFactory, TimeProvider timeProvider) : ISourceScraper
{
    private const string MatchVersion = "name-match-v2";
    private const double StrongScore = 95;

    public string SourceCode => dataset.Code;

    public async Task<SourceScrapeResult> SearchAsync(SourceQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var settings = query.Settings;
        var subject = query.Subject;
        var endpoint = settings.GetString("endpoint", dataset.DefaultEndpoint);
        var detailsUrl = settings.GetString("detailsUrl", dataset.DefaultDetailsUrl);
        var minScore = (double)Math.Clamp(settings.GetDecimal("minScore", 85), 50, 100);
        var maxMatches = Math.Clamp(settings.GetInt("maxMatches", 25), 1, 100);

        var digits = new string((subject.TaxId ?? string.Empty).Where(char.IsDigit).ToArray());
        var normalizedSubject = NameNormalizer.Normalize(subject.Name, subject.Type);
        var client = httpClientFactory.CreateClient(SourceHttp.ClientName);
        var rows = await FetchAsync(client, new Uri($"{endpoint}?$limit=200&$q={Uri.EscapeDataString(subject.Name)}"), cancellationToken);
        if (digits.Length >= 5 && dataset.DocumentField is not null && dataset.DocumentSearchable)
        {
            var where = Uri.EscapeDataString($"{dataset.DocumentField} like '%{digits}%'");
            rows.AddRange(await FetchAsync(client, new Uri($"{endpoint}?$limit=200&$where={where}"), cancellationToken));
        }

        var target = NormalizedName.For(subject.Name, subject.Type);
        var matches = new List<SocrataMatch>();
        foreach (var row in rows)
        {
            var name = string.Join(' ', dataset.NameFields.Select(field => row.TextOrNull(field)).Where(part => part is not null));
            var document = dataset.DocumentField is null ? null : row.TextOrNull(dataset.DocumentField);
            var documentMatch = digits.Length >= 5 && document is not null && new string(document.Where(char.IsDigit).ToArray()) == digits;
            var score = name.Length == 0 ? 0 : NameSimilarity.Score(target, NormalizedName.For(name, subject.Type));
            if (!documentMatch && score < minScore)
            {
                continue;
            }

            var details = new Dictionary<string, string>();
            foreach (var (label, column) in dataset.Details)
            {
                if (row.TextOrNull(column) is { } value)
                {
                    details[label] = value;
                }
            }

            matches.Add(new SocrataMatch(
                name,
                document,
                dataset.ReferenceField is null ? null : row.TextOrNull(dataset.ReferenceField),
                dataset.AmountField is null ? null : Money(row, dataset.AmountField),
                dataset.DateField is null ? null : Date(row, dataset.DateField),
                details,
                documentMatch ? 100 : score,
                documentMatch ? document : null));
        }

        var best = matches
            .GroupBy(m => (m.Reference, m.Name, m.EventDate))
            .Select(g => g.First())
            .OrderByDescending(m => m.Score)
            .ThenByDescending(m => m.EventDate)
            .Take(maxMatches)
            .ToList();

        var listName = dataset.ListName;
        var payload = new SocrataPayload(listName, endpoint, timeProvider.GetUtcNow(), normalizedSubject, subject.TaxId, minScore, best);
        var summary = best.Count == 0
            ? $"No matches in {listName}."
            : $"{(best.Count == 1 ? "1 possible match" : $"{best.Count} possible matches")} in {listName}. Main one: {best[0].Name} ({best[0].Score.ToString("0.#", CultureInfo.InvariantCulture)}/100).";

        return new SourceScrapeResult
        {
            HasMatches = best.Count > 0,
            MatchCount = best.Count,
            Summary = summary,
            PayloadSchemaVersion = 1,
            Payload = SourceScrapeResult.ToPayload(payload),
            Findings = [.. best.Select(m => ToFinding(m, detailsUrl))],
            Evidences = [new CapturedEvidence(EvidenceKinds.Html, BuildReport(payload).ToBytes())],
        };
    }

    private FindingMessage ToFinding(SocrataMatch match, string detailsUrl)
    {
        var strong = match.MatchedDocument is not null || match.Score >= StrongScore;
        var reason = strong ? "the registered person or company matches" : "possible namesake, verify with other data";
        var extra = match.Details.Count == 0
            ? string.Empty
            : " " + string.Join(". ", match.Details.Select(pair => $"{pair.Key}: {pair.Value}")) + ".";
        var amount = match.Amount is { } value ? $" Value: COP {value.ToString("N0", CultureInfo.InvariantCulture)}." : string.Empty;
        return new FindingMessage
        {
            FindingType = dataset.FindingType,
            RiskCategory = dataset.RiskCategory,
            Severity = !strong ? Severities.Low : dataset.Registry ? Severities.Medium : Severities.High,
            ClassifierVersion = MatchVersion,
            Relevance = Math.Round((decimal)match.Score / 100m, 3),
            MatchedName = match.Name,
            MatchedDocument = match.MatchedDocument,
            Score = (decimal)match.Score,
            Description = $"{dataset.ListName}: {match.Name} – {reason}.{(match.Reference is null ? string.Empty : $" Referencia {match.Reference}.")}{extra}{amount}",
            EventDate = match.EventDate,
            Amount = match.Amount,
            Url = detailsUrl,
        };
    }

    private EvidenceReport BuildReport(SocrataPayload payload) =>
        new EvidenceReport($"Search record – {dataset.ListName}", timeProvider.GetUtcNow())
            .Fields("Search", new Dictionary<string, string?>
            {
                ["Source"] = payload.Source,
                ["Endpoint"] = payload.Endpoint,
                ["Normalized name"] = payload.NormalizedName,
                ["Document"] = payload.TaxId,
            })
            .Table(
                "Possible matches",
                ["Name", "Document", "Reference", "Date", "Detail", "Score"],
                payload.Matches.Select(m => (IReadOnlyList<string?>)
                [
                    m.Name,
                    m.Document,
                    m.Reference,
                    m.EventDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    string.Join("; ", m.Details.Select(pair => $"{pair.Key}: {pair.Value}")),
                    m.Score.ToString("0.#", CultureInfo.InvariantCulture),
                ]),
                "No matches were found.");

    private async Task<List<JsonElement>> FetchAsync(HttpClient client, Uri uri, CancellationToken cancellationToken)
    {
        var response = await SourceHttp.GetTextAsync(client, uri, dataset.ListName, cancellationToken);
        try
        {
            using var document = JsonDocument.Parse(response.Content);
            return document.RootElement.ValueKind == JsonValueKind.Array
                ? [.. document.RootElement.EnumerateArray().Select(e => e.Clone())]
                : throw new SourceException(SearchErrorCodes.ParseError, $"{dataset.Code} responded with an unexpected format.", retryable: true);
        }
        catch (JsonException exception)
        {
            throw new SourceException(SearchErrorCodes.ParseError, $"{dataset.Code} did not respond with valid JSON: {exception.Message}", retryable: true, exception);
        }
    }
    private static decimal? Money(JsonElement row, string name) =>
        row.TextOrNull(name) is { } text && decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out var value) ? value : null;

    private static DateOnly? Date(JsonElement row, string name)
    {
        if (row.TextOrNull(name) is not { Length: >= 10 } text)
        {
            return null;
        }

        var head = text[..10];
        return DateOnly.TryParseExact(head, ["yyyy-MM-dd", "dd/MM/yyyy"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;
    }
}
