using System.Globalization;
using System.Text.Json;
using Radar.Contracts;
using Radar.Sources.Matching;

namespace Radar.Sources.Colombia;

/// <summary>Fines and sanctions on SECOP I contractors (Colombia Compra Eficiente), through the Socrata API of datos.gov.co.</summary>
/// <remarks>Settings: <c>endpoint</c>, <c>detailsUrl</c>, <c>minScore</c> (85) and <c>maxMatches</c> (25).</remarks>
public sealed class SecopScraper(IHttpClientFactory httpClientFactory, TimeProvider timeProvider) : ISourceScraper
{
    public const string Code = "SECOP";
    public const string DefaultEndpoint = "https://www.datos.gov.co/resource/4n4q-k399.json";
    public const string DefaultDetailsUrl = "https://www.datos.gov.co/d/4n4q-k399";
    private const string ListName = "SECOP I – Fines and sanctions (Colombia)";
    private const string MatchVersion = "name-match-v2";
    private const double StrongScore = 95;

    public string SourceCode => Code;

    public async Task<SourceScrapeResult> SearchAsync(SourceQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var settings = query.Settings;
        var subject = query.Subject;
        var endpoint = settings.GetString("endpoint", DefaultEndpoint);
        var detailsUrl = settings.GetString("detailsUrl", DefaultDetailsUrl);
        var minScore = (double)Math.Clamp(settings.GetDecimal("minScore", 85), 50, 100);
        var maxMatches = Math.Clamp(settings.GetInt("maxMatches", 25), 1, 100);

        var digits = new string((subject.TaxId ?? string.Empty).Where(char.IsDigit).ToArray());
        var normalizedSubject = NameNormalizer.Normalize(subject.Name, subject.Type);
        var client = httpClientFactory.CreateClient(SourceHttp.ClientName);
        var rows = await FetchAsync(client, new Uri($"{endpoint}?$limit=200&$q={Uri.EscapeDataString(subject.Name)}"), cancellationToken);
        if (digits.Length >= 5)
        {
            var where = Uri.EscapeDataString($"documento_contratista like '%{digits}%'");
            rows.AddRange(await FetchAsync(client, new Uri($"{endpoint}?$limit=200&$where={where}"), cancellationToken));
        }

        var target = NormalizedName.For(subject.Name, subject.Type);
        var matches = new List<SecopMatch>();
        foreach (var row in rows)
        {
            var name = Text(row, "nombre_contratista");
            var document = Text(row, "documento_contratista");
            var documentMatch = digits.Length >= 5 && document is not null && new string(document.Where(char.IsDigit).ToArray()) == digits;
            var score = name is null ? 0 : NameSimilarity.Score(target, NormalizedName.For(name, subject.Type));
            if (!documentMatch && score < minScore)
            {
                continue;
            }

            matches.Add(new SecopMatch(
                name ?? string.Empty,
                document,
                Text(row, "nombre_entidad"),
                Text(row, "numero_de_resolucion"),
                Text(row, "numero_de_contrato"),
                Money(row, "valor_sancion"),
                Date(row, "fecha_de_publicacion"),
                Text(row, "ruta_de_proceso"),
                documentMatch ? 100 : score,
                documentMatch ? document : null));
        }

        var best = matches
            .GroupBy(m => (m.Resolution, m.Name, m.Contract))
            .Select(g => g.First())
            .OrderByDescending(m => m.Score)
            .ThenByDescending(m => m.PublishedOn)
            .Take(maxMatches)
            .ToList();

        var payload = new SecopPayload(ListName, endpoint, timeProvider.GetUtcNow(), normalizedSubject, subject.TaxId, minScore, best);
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
            Findings = [.. best.Select(m => ToFinding(m, detailsUrl))],
            Evidences = [new CapturedEvidence(EvidenceKinds.Html, BuildReport(payload).ToBytes())],
        };
    }

    private static FindingMessage ToFinding(SecopMatch match, string detailsUrl)
    {
        var strong = match.MatchedDocument is not null || match.Score >= StrongScore;
        var amount = match.Amount is { } value ? $" Value: COP {value.ToString("N0", CultureInfo.InvariantCulture)}." : string.Empty;
        var reason = strong ? "the sanctioned contractor matches" : "possible namesake, verify with other data";
        return new FindingMessage
        {
            FindingType = FindingTypes.Sanction,
            RiskCategory = "SanctionsLists",
            Severity = strong ? Severities.High : Severities.Low,
            ClassifierVersion = MatchVersion,
            Relevance = Math.Round((decimal)match.Score / 100m, 3),
            MatchedName = match.Name,
            MatchedDocument = match.MatchedDocument,
            Score = (decimal)match.Score,
            Description = $"Fine/sanction in SECOP I: {match.Name} – {reason}. Entity: {match.Entity}. Resolution {match.Resolution}.{amount}",
            EventDate = match.PublishedOn,
            Amount = match.Amount,
            Url = string.IsNullOrWhiteSpace(match.ProcessUrl) ? detailsUrl : match.ProcessUrl,
        };
    }

    private EvidenceReport BuildReport(SecopPayload payload) =>
        new EvidenceReport($"Search record – {ListName}", timeProvider.GetUtcNow())
            .Fields("Search", new Dictionary<string, string?>
            {
                ["Source"] = payload.Source,
                ["Endpoint"] = payload.Endpoint,
                ["Normalized name"] = payload.NormalizedName,
                ["Document"] = payload.TaxId,
            })
            .Table(
                "Possible matches",
                ["Contractor", "Document", "Entity", "Resolution", "Contract", "Value (COP)", "Published", "Score"],
                payload.Matches.Select(m => (IReadOnlyList<string?>)
                [
                    m.Name, m.Document, m.Entity, m.Resolution, m.Contract,
                    m.Amount?.ToString("N0", CultureInfo.InvariantCulture),
                    m.PublishedOn?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    m.Score.ToString("0.#", CultureInfo.InvariantCulture),
                ]),
                "No matches were found.");

    private static async Task<List<JsonElement>> FetchAsync(HttpClient client, Uri uri, CancellationToken cancellationToken)
    {
        var response = await SourceHttp.GetTextAsync(client, uri, ListName, cancellationToken);
        try
        {
            using var document = JsonDocument.Parse(response.Content);
            return document.RootElement.ValueKind == JsonValueKind.Array
                ? [.. document.RootElement.EnumerateArray().Select(e => e.Clone())]
                : throw new SourceException(SearchErrorCodes.ParseError, "SECOP responded with an unexpected format.", retryable: true);
        }
        catch (JsonException exception)
        {
            throw new SourceException(SearchErrorCodes.ParseError, $"SECOP did not respond with valid JSON: {exception.Message}", retryable: true, exception);
        }
    }

    private static string? Text(JsonElement row, string name)
    {
        if (row.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Object && value.TryGetProperty("url", out var url))
        {
            return url.GetString();
        }

        return row.TextOrNull(name);
    }

    private static decimal? Money(JsonElement row, string name) =>
        Text(row, name) is { } text && decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out var value) ? value : null;

    private static DateOnly? Date(JsonElement row, string name) =>
        Text(row, name) is { Length: >= 10 } text && DateOnly.TryParse(text.AsSpan(0, 10), CultureInfo.InvariantCulture, out var date) ? date : null;
}
