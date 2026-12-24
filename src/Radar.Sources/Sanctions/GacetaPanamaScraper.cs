using System.Globalization;
using AngleSharp.Html.Parser;
using Radar.Contracts;
using Radar.Sources.Browser;
using Radar.Sources.Matching;

namespace Radar.Sources.Sanctions;

/// <summary>
/// Gaceta Oficial de Panama: advanced search by title keywords (the form needs a session token, so it is filled in a browser) and keeps
/// the documents whose title names the subject, with the issuing entity and the gazette number.
/// </summary>
/// <remarks>Settings: <c>baseUrl</c>, <c>minScore</c> (0.95), <c>maxMatches</c> (10) and <c>timeoutSeconds</c> (60).</remarks>
public sealed class GacetaPanamaScraper(IBrowserProvider browserProvider, TimeProvider timeProvider) : ISourceScraper
{
    public const string Code = "GACETAPA";
    public const string DefaultBaseUrl = "https://www.gacetaoficial.gob.pa";

    public string SourceCode => Code;

    /// <summary>Reads the result tables of the advanced search page.</summary>
    public static IReadOnlyList<GacetaNorm> Parse(string html)
    {
        ArgumentNullException.ThrowIfNull(html);

        var document = new HtmlParser().ParseDocument(html);
        var norms = new List<GacetaNorm>();
        foreach (var table in document.QuerySelectorAll("#resultados-busqueda table"))
        {
            var link = table.QuerySelector("a[href*='/documento/']");
            var header = table.QuerySelector("td p")?.TextContent;
            if (link is null || header is null)
            {
                continue;
            }

            var entity = Clean(table.QuerySelector("h6")?.TextContent ?? string.Empty);
            var kind = Clean(table.QuerySelector("p.fw-bolder")?.TextContent ?? string.Empty);
            var date = table.QuerySelector("small")?.TextContent;
            norms.Add(new GacetaNorm(
                $"{kind} ({entity}), {Clean(header)}".Replace("  ", " ", StringComparison.Ordinal),
                Clean(link.TextContent),
                ParseDate(date),
                link.GetAttribute("href") ?? string.Empty));
        }

        return norms;
    }

    public async Task<SourceScrapeResult> SearchAsync(SourceQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        var settings = query.Settings;
        var subject = query.Subject;
        var baseUrl = settings.GetString("baseUrl", DefaultBaseUrl).TrimEnd('/');
        var minScore = Math.Clamp(settings.GetDecimal("minScore", 0.95m), 0.5m, 1m);
        var maxMatches = Math.Clamp(settings.GetInt("maxMatches", 10), 1, 50);
        var url = new Uri($"{baseUrl}/busqueda-avanzada");
        var timeout = settings.GetInt("timeoutSeconds", 60);
        var html = await BrowserHtmlFetcher.GetHtmlAsync(
            browserProvider,
            url,
            "Gaceta Oficial de Panama",
            headed: false,
            timeout,
            async page =>
            {
                await page.FillAsync("#titulo", subject.Name);
                await page.ClickAsync("#formBusquedaAvanzada button[type=submit]");
                await page.WaitForSelectorAsync("#resultados-busqueda p.text-primary");
            },
            cancellationToken);

        var norms = Parse(html)
            .Select(norm => (Norm: norm, Score: SubjectMentionScorer.Score(subject.Name, subject.Type, norm.Summary)))
            .Where(hit => hit.Score >= minScore)
            .OrderByDescending(hit => hit.Score)
            .ThenByDescending(hit => hit.Norm.PublishedOn)
            .Take(maxMatches)
            .ToList();

        var report = new EvidenceReport("Search record - Gaceta Oficial de Panama", timeProvider.GetUtcNow())
            .Fields("Search", new Dictionary<string, string?> { ["Url"] = url.ToString(), ["Name"] = subject.Name })
            .Table(
                "Documents that name the subject",
                ["Document", "Title", "Published", "Link"],
                norms.Select(m => (IReadOnlyList<string?>)[m.Norm.Title, m.Norm.Summary, m.Norm.PublishedOn?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), m.Norm.Url]),
                "No document names the subject.");
        return new SourceScrapeResult
        {
            HasMatches = norms.Count > 0,
            MatchCount = norms.Count,
            Summary = norms.Count == 0 ? "No document of the Gaceta Oficial de Panama names the subject." : $"{norms.Count} document(s) of the Gaceta Oficial de Panama name the subject. Latest: {norms[0].Norm.Title}.",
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
                    Description = $"Gaceta Oficial de Panama: {m.Norm.Title}. {m.Norm.Summary}".Trim(),
                    Url = m.Norm.Url,
                }),
            ],
            Evidences = [new CapturedEvidence(EvidenceKinds.Html, report.ToBytes())],
        };
    }

    private static string Clean(string text) => string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static DateOnly? ParseDate(string? text)
    {
        var value = text?.Replace("del ", string.Empty, StringComparison.OrdinalIgnoreCase).Trim();
        return DateTime.TryParse(value, CultureInfo.GetCultureInfo("es-PA"), DateTimeStyles.None, out var parsed) ? DateOnly.FromDateTime(parsed) : null;
    }
}
