using System.Globalization;
using AngleSharp.Html.Parser;
using Radar.Contracts;
using Radar.Sources.Matching;

namespace Radar.Sources.Sanctions;

/// <summary>Gaceta Oficial de Bolivia: full-text search of the norms published in the gazette; keeps the norms whose text names the subject.</summary>
/// <remarks>Settings: <c>baseUrl</c>, <c>minScore</c> (0.95) and <c>maxMatches</c> (10).</remarks>
public sealed class GacetaBoliviaScraper(IHttpClientFactory httpClientFactory, TimeProvider timeProvider) : ISourceScraper
{
    public const string Code = "GACETABO";
    public const string DefaultBaseUrl = "https://www.gacetaoficialdebolivia.gob.bo";

    public string SourceCode => Code;

    public async Task<SourceScrapeResult> SearchAsync(SourceQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        var settings = query.Settings;
        var subject = query.Subject;
        var baseUrl = settings.GetString("baseUrl", DefaultBaseUrl).TrimEnd('/');
        var minScore = Math.Clamp(settings.GetDecimal("minScore", 0.95m), 0.5m, 1m);
        var maxMatches = Math.Clamp(settings.GetInt("maxMatches", 10), 1, 50);
        var client = httpClientFactory.CreateClient(SourceHttp.ClientName);
        var uri = new Uri($"{baseUrl}/normas/busquedag1?q={Uri.EscapeDataString(subject.Name)}&k=&s=1");
        var response = await SourceHttp.GetTextAsync(client, uri, "Gaceta Oficial de Bolivia", cancellationToken);

        var norms = Parse(response.Content, baseUrl)
            .Select(norm => (Norm: norm, Score: SubjectMentionScorer.Score(subject.Name, subject.Type, $"{norm.Title}. {norm.Summary}")))
            .Where(hit => hit.Score >= minScore)
            .OrderByDescending(hit => hit.Score)
            .ThenByDescending(hit => hit.Norm.PublishedOn)
            .Take(maxMatches)
            .ToList();

        var report = new EvidenceReport("Search record - Gaceta Oficial de Bolivia", timeProvider.GetUtcNow())
            .Fields("Search", new Dictionary<string, string?> { ["Url"] = uri.GetLeftPart(UriPartial.Path), ["Name"] = subject.Name })
            .Table(
                "Norms that name the subject",
                ["Norm", "Published", "Link"],
                norms.Select(m => (IReadOnlyList<string?>)[m.Norm.Title, m.Norm.PublishedOn?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), m.Norm.Url]),
                "No norm names the subject.");
        return new SourceScrapeResult
        {
            HasMatches = norms.Count > 0,
            MatchCount = norms.Count,
            Summary = norms.Count == 0 ? "No norm of the Gaceta Oficial de Bolivia names the subject." : $"{norms.Count} norm(s) of the Gaceta Oficial de Bolivia name the subject. Latest: {norms[0].Norm.Title}.",
            PayloadSchemaVersion = 1,
            Payload = SourceScrapeResult.ToPayload(new GacetaPayload(subject.Name, norms.Count)),
            Findings =
            [
                .. norms.Select(m => new FindingMessage
                {
                    FindingType = FindingTypes.PublicContract,
                    RiskCategory = "GovernmentPepLinks",
                    Severity = Severities.Low,
                    ClassifierVersion = "name-mention-v1",
                    Relevance = Math.Round(m.Score, 3),
                    MatchedName = subject.Name,
                    Score = m.Score * 100m,
                    EventDate = m.Norm.PublishedOn,
                    Description = $"Gaceta Oficial de Bolivia: {m.Norm.Title}. {m.Norm.Summary}".Trim(),
                    Url = m.Norm.Url,
                }),
            ],
            Evidences = [new CapturedEvidence(EvidenceKinds.Html, report.ToBytes())],
        };
    }

    /// <summary>Reads the norm cards of a search results page.</summary>
    public static IReadOnlyList<GacetaNorm> Parse(string html, string baseUrl)
    {
        ArgumentNullException.ThrowIfNull(html);

        var document = new HtmlParser().ParseDocument(html);
        var norms = new List<GacetaNorm>();
        foreach (var card in document.QuerySelectorAll(".card-body"))
        {
            var title = card.QuerySelector("h6")?.TextContent.Trim();
            var link = card.ParentElement?.QuerySelector("a[href*='/normas/verGratis_gob/']")?.GetAttribute("href");
            if (string.IsNullOrEmpty(title) || link is null)
            {
                continue;
            }

            var published = System.Text.RegularExpressions.Regex.Match(card.TextContent, @"Fecha de Publicaci.n:\s*(?<date>\d{4}-\d{2}-\d{2})");
            norms.Add(new GacetaNorm(
                string.Join(' ', title.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)),
                string.Join(' ', (card.QuerySelector(".contentpaneopen")?.TextContent ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)),
                published.Success && DateOnly.TryParseExact(published.Groups["date"].Value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null,
                $"{baseUrl}{link}"));
        }

        return norms;
    }
}
