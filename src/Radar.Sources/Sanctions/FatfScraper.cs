using Radar.Contracts;

namespace Radar.Sources.Sanctions;

/// <summary>
/// FATF/GAFI high-risk jurisdictions ("black list") and jurisdictions under increased monitoring ("grey list"): a finding when the
/// country of the subject is on either list. The FATF site sits behind a Cloudflare challenge, so the lists are kept in the settings
/// of the source (ISO 3166 alpha-2 codes) and updated after each plenary.
/// </summary>
/// <remarks>Settings: <c>highRisk</c>, <c>increasedMonitoring</c> (comma-separated country codes) and <c>listVersion</c>.</remarks>
public sealed class FatfScraper(TimeProvider timeProvider) : ISourceScraper
{
    public const string Code = "GAFI";
    public const string DetailsUrl = "https://www.fatf-gafi.org/en/countries/black-and-grey-lists.html";

    public string SourceCode => Code;

    public Task<SourceScrapeResult> SearchAsync(SourceQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        var settings = query.Settings;
        var country = query.Subject.Country?.Trim().ToUpperInvariant();
        var version = settings.GetString("listVersion", "unknown");
        var listName = Classify(country, Split(settings.GetString("highRisk", string.Empty)), Split(settings.GetString("increasedMonitoring", string.Empty)));
        var payload = new FatfPayload(country, listName, version);
        var report = new EvidenceReport("Search record - FATF jurisdictions", timeProvider.GetUtcNow())
            .Fields("Search", new Dictionary<string, string?>
            {
                ["Country"] = country,
                ["List"] = listName ?? "Not listed",
                ["List version"] = version,
            });

        var high = listName == "High-risk jurisdictions subject to a call for action";
        var result = new SourceScrapeResult
        {
            HasMatches = listName is not null,
            MatchCount = listName is null ? 0 : 1,
            Summary = listName is null ? "The country of the subject is not on the FATF lists." : $"The country of the subject is on the FATF list: {listName}.",
            PayloadSchemaVersion = 1,
            Payload = SourceScrapeResult.ToPayload(payload),
            Findings = listName is null
                ?
                []
                :
                [
                    new FindingMessage
                    {
                        FindingType = FindingTypes.Sanction,
                        RiskCategory = "OtherAdverse",
                        Severity = high ? Severities.High : Severities.Medium,
                        ClassifierVersion = "country-list-v1",
                        Relevance = 1m,
                        MatchedName = country,
                        Score = 100m,
                        Description = $"FATF: {country} is on the list \"{listName}\" (version {version}).",
                        Url = DetailsUrl,
                    },
                ],
            Evidences = [new CapturedEvidence(EvidenceKinds.Html, report.ToBytes())],
        };
        return Task.FromResult(result);
    }

    /// <summary>The FATF list a country code is on, or <see langword="null"/>.</summary>
    public static string? Classify(string? country, IReadOnlyCollection<string> highRisk, IReadOnlyCollection<string> increasedMonitoring)
    {
        ArgumentNullException.ThrowIfNull(highRisk);
        ArgumentNullException.ThrowIfNull(increasedMonitoring);

        if (string.IsNullOrWhiteSpace(country))
        {
            return null;
        }

        if (highRisk.Contains(country, StringComparer.OrdinalIgnoreCase))
        {
            return "High-risk jurisdictions subject to a call for action";
        }

        return increasedMonitoring.Contains(country, StringComparer.OrdinalIgnoreCase) ? "Jurisdictions under increased monitoring" : null;
    }

    private static string[] Split(string value) => value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
