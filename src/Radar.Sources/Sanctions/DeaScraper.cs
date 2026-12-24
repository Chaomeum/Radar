using System.Globalization;
using AngleSharp.Html.Parser;
using Radar.Contracts;
using Radar.Sources.Browser;
using Radar.Sources.Matching;

namespace Radar.Sources.Sanctions;

/// <summary>
/// DEA fugitives: searches the public fugitives view of dea.gov by name and keeps the fugitives whose name matches the subject.
/// dea.gov answers 403 (Akamai) to headless Chromium and to HTTP clients, so it is read with a visible browser.
/// </summary>
/// <remarks>Settings: <c>baseUrl</c>, <c>minScore</c> (0.85), <c>maxMatches</c> (10) and <c>timeoutSeconds</c> (60).</remarks>
public sealed class DeaScraper(IBrowserProvider browserProvider, TimeProvider timeProvider) : ISourceScraper
{
    public const string Code = "DEA";
    public const string DefaultBaseUrl = "https://www.dea.gov";

    public string SourceCode => Code;

    /// <summary>Reads the fugitive cards of a search results page.</summary>
    public static IReadOnlyList<DeaFugitive> Parse(string html, string baseUrl)
    {
        ArgumentNullException.ThrowIfNull(html);

        var document = new HtmlParser().ParseDocument(html);
        var fugitives = new List<DeaFugitive>();
        foreach (var link in document.QuerySelectorAll("h3.teaser__heading a"))
        {
            var name = Clean(link.TextContent);
            var href = link.GetAttribute("href");
            if (name.Length == 0 || href is null)
            {
                continue;
            }

            var charges = document.QuerySelectorAll(".teaser__body").FirstOrDefault(body => body.Contains(link))?.QuerySelector(".teaser__text");
            fugitives.Add(new DeaFugitive(name, charges is null ? string.Empty : Clean(charges.TextContent), new Uri(new Uri(baseUrl), href).ToString()));
        }

        return fugitives;
    }

    public async Task<SourceScrapeResult> SearchAsync(SourceQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        var settings = query.Settings;
        var subject = query.Subject;
        var baseUrl = settings.GetString("baseUrl", DefaultBaseUrl).TrimEnd('/');
        var minScore = Math.Clamp(settings.GetDecimal("minScore", 0.85m), 0.5m, 1m);
        var maxMatches = Math.Clamp(settings.GetInt("maxMatches", 10), 1, 50);
        var url = new Uri($"{baseUrl}/fugitives/all?keywords={Uri.EscapeDataString(subject.Name)}");
        var html = await BrowserHtmlFetcher.GetHtmlAsync(browserProvider, url, "DEA", headed: true, settings.GetInt("timeoutSeconds", 60), null, cancellationToken);

        var matches = Parse(html, baseUrl)
            .Select(fugitive => (Fugitive: fugitive, Score: SubjectMentionScorer.Score(subject.Name, subject.Type, fugitive.Name)))
            .Where(hit => hit.Score >= minScore)
            .OrderByDescending(hit => hit.Score)
            .Take(maxMatches)
            .ToList();

        var report = new EvidenceReport("Search record - DEA fugitives", timeProvider.GetUtcNow())
            .Fields("Search", new Dictionary<string, string?> { ["Url"] = url.ToString(), ["Name"] = subject.Name })
            .Table(
                "Fugitives that match the subject",
                ["Fugitive", "Score", "Charges", "Link"],
                matches.Select(m => (IReadOnlyList<string?>)[m.Fugitive.Name, (m.Score * 100m).ToString("0.#", CultureInfo.InvariantCulture), m.Fugitive.Charges, m.Fugitive.Url]),
                "No DEA fugitive matches the subject.");
        return new SourceScrapeResult
        {
            HasMatches = matches.Count > 0,
            MatchCount = matches.Count,
            Summary = matches.Count == 0 ? "No DEA fugitive matches the subject." : $"{matches.Count} DEA fugitive(s) match the subject. Main one: {matches[0].Fugitive.Name}.",
            PayloadSchemaVersion = 1,
            Payload = SourceScrapeResult.ToPayload(new GacetaPayload(subject.Name, matches.Count)),
            Findings =
            [
                .. matches.Select(m => new FindingMessage
                {
                    FindingType = FindingTypes.Sanction,
                    RiskCategory = "TerrorismOrganizedCrime",
                    Severity = m.Score >= 0.95m ? Severities.High : Severities.Low,
                    ClassifierVersion = "name-match-v2",
                    Relevance = Math.Round(m.Score, 3),
                    MatchedName = m.Fugitive.Name,
                    Score = m.Score * 100m,
                    Description = $"DEA fugitive: {m.Fugitive.Name}. {m.Fugitive.Charges}".Trim(),
                    Url = m.Fugitive.Url,
                }),
            ],
            Evidences = [new CapturedEvidence(EvidenceKinds.Html, report.ToBytes())],
        };
    }

    private static string Clean(string text) => string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}
