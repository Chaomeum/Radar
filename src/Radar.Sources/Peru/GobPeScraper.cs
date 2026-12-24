using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Radar.Contracts;
using Radar.Sources.AdverseMedia;
using Radar.Sources.Classification;
using Radar.Sources.Findings;
using Radar.Sources.Matching;

namespace Radar.Sources.Peru;

/// <summary>
/// Search on gob.pe, the Peruvian State platform: news releases, regulations, resolutions and reports published by the
/// ministries, regulators and municipalities. It uses the JSON behind the public search page; no captcha involved.
/// </summary>
/// <remarks>
/// Publications that do not mention the subject are discarded; the others are classified by meaning like an article of
/// the adverse media source, and only the adverse ones become findings. Settings: <c>baseUrl</c>, <c>maxPages</c> (3),
/// <c>maxClassifications</c> (30), <c>minMentionScore</c> (0.5), <c>minRelevance</c> (0.6), <c>maxFindings</c> (20)
/// and <c>usesRiskTaxonomy</c>.
/// </remarks>
public sealed partial class GobPeScraper(IHttpClientFactory httpClientFactory, TimeProvider timeProvider, IRiskClassifier classifier, ILogger<GobPeScraper> logger) : ISourceScraper
{
    public const string Code = "GOBPE";
    public const string DefaultBaseUrl = "https://www.gob.pe";
    private const string SourceName = "gob.pe – Peruvian State platform";
    private const int PageSize = 25;
    private const string ClassifierError = "classifier_error";
    private const int PayloadSchemaVersion = 1;

    private static readonly Dictionary<string, int> Months = new(StringComparer.OrdinalIgnoreCase)
    {
        ["enero"] = 1,
        ["febrero"] = 2,
        ["marzo"] = 3,
        ["abril"] = 4,
        ["mayo"] = 5,
        ["junio"] = 6,
        ["julio"] = 7,
        ["agosto"] = 8,
        ["setiembre"] = 9,
        ["septiembre"] = 9,
        ["octubre"] = 10,
        ["noviembre"] = 11,
        ["diciembre"] = 12,
    };

    public string SourceCode => Code;

    public async Task<SourceScrapeResult> SearchAsync(SourceQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (query.RiskTaxonomy.Count == 0)
        {
            throw new SourceException(SearchErrorCodes.WorkerError, "The gob.pe search arrived without the risk taxonomy.", retryable: false);
        }

        var settings = query.Settings;
        var baseUrl = settings.GetString("baseUrl", DefaultBaseUrl).TrimEnd('/');
        var maxPages = Math.Clamp(settings.GetInt("maxPages", 3), 1, 10);
        var maxClassifications = Math.Clamp(settings.GetInt("maxClassifications", 30), 1, 100);
        var minMention = settings.GetDecimal("minMentionScore", 0.5m);
        var minRelevance = settings.GetDecimal("minRelevance", 0.6m);
        var maxFindings = Math.Clamp(settings.GetInt("maxFindings", 20), 1, 100);

        var subject = query.Subject;
        var searchName = NameNormalizer.DisplayCore(subject.Name, subject.Type).Replace("\"", string.Empty, StringComparison.Ordinal).Trim();
        var term = subject.Type == SubjectType.Company ? $"\"{searchName}\"" : searchName;
        var client = httpClientFactory.CreateClient(SourceHttp.ClientName);

        var (publications, total) = await FetchAsync(client, baseUrl, term, maxPages, cancellationToken);
        var screened = publications
            .Select(publication => (Publication: publication, Mentions: SubjectMentionScorer.Find(subject.Name, subject.Type, publication.Title + "\n" + publication.Excerpt, minMention)))
            .Where(item => item.Mentions.Score >= minMention)
            .OrderByDescending(item => item.Mentions.Score)
            .ThenByDescending(item => item.Publication.PublishedOn ?? DateOnly.MinValue)
            .ToList();

        var reviewed = screened.Take(maxClassifications).ToList();
        var classifications = new RiskClassification[reviewed.Count];
        var keys = new string[reviewed.Count];
        var reusing = ReusingRiskClassifier.For(classifier, query, PayloadSchemaVersion, ReadClassifications, logger);
        await Parallel.ForEachAsync(
            Enumerable.Range(0, reviewed.Count),
            new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = cancellationToken },
            async (index, token) => (classifications[index], keys[index]) = await ClassifyAsync(query, reusing, reviewed[index].Publication, reviewed[index].Mentions, token));

        // The same release republished by several agencies is one fact (ADR 0015): the most severe copy represents it.
        var adverse = FactGroups.ByTitleAndDate(
                reviewed
                    .Select((item, index) => (item.Publication, Classification: classifications[index]))
                    .Where(item => AdverseFacts.IsFinding(item.Classification, minRelevance))
                    .OrderByDescending(item => Severities.Rank(item.Classification.MostSevere?.Severity))
                    .ThenByDescending(item => item.Classification.Relevance),
                item => item.Publication.Title,
                item => item.Publication.PublishedOn)
            .Take(maxFindings)
            .Select(group => (Group: group, Categories: AdverseFacts.MergeCategories(group.Select(item => item.Classification))))
            .ToList();
        var conduct = adverse.Count(fact => AdverseFacts.IsConduct(fact.Categories));

        var retrievedAt = timeProvider.GetUtcNow();
        var findings = adverse.SelectMany(fact => ToFindings(fact.Group, fact.Categories, searchName, baseUrl)).ToList();
        var summary = Summarize(searchName, total, screened.Count, adverse.Count, conduct);
        var searchUrl = $"{baseUrl}/busquedas?term={Uri.EscapeDataString(term)}";
        var payload = new
        {
            query = term,
            searchUrl,
            totalResults = total,
            mentioningSubject = screened.Count,
            classified = reviewed.Count,
            adverse = adverse.Count,
            conduct,
            governmentLinks = adverse.Count - conduct,
            facts = adverse.Select(fact => new
            {
                title = fact.Group[0].Publication.Title,
                publishedOn = fact.Group[0].Publication.PublishedOn,
                institutions = fact.Group.Select(item => item.Publication.Institution).OfType<string>().Distinct(StringComparer.Ordinal),
                urls = fact.Group.Select(item => item.Publication.Url(baseUrl)).Distinct(StringComparer.Ordinal),
                categories = fact.Categories.Select(category => new { category.Code, category.Severity }),
                isConduct = AdverseFacts.IsConduct(fact.Categories),
            }),
            classifier = classifier.Version,
            publications = reviewed.Select((item, index) => new
            {
                title = item.Publication.Title,
                institution = item.Publication.Institution,
                kind = item.Publication.Kind,
                publishedOn = item.Publication.PublishedOn,
                url = item.Publication.Url(baseUrl),
                mentionScore = item.Mentions.Score,
                snippets = item.Mentions.Snippets,
                isAdverse = classifications[index].IsAdverse,
                relevance = classifications[index].Relevance,
                involvement = classifications[index].Involvement,
                categories = classifications[index].Categories.Select(category => new { category.Code, category.Severity }),
                classificationKey = keys[index],
                classification = AdverseMediaClassificationPayload.From(classifications[index]),
            }),
            retrievedAt,
        };

        var report = new EvidenceReport($"Search record – {SourceName}", retrievedAt)
            .Fields("Result", new Dictionary<string, string?> { ["Summary"] = summary, ["Search"] = searchUrl, ["Classifier"] = classifier.Version })
            .Table(
                "Publications that mention the subject",
                ["Date", "Institution", "Type", "Title", "Adverse"],
                reviewed.Select((item, index) => (IReadOnlyList<string?>)
                [
                    item.Publication.PublishedOn?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    item.Publication.Institution,
                    item.Publication.Kind,
                    item.Publication.Title,
                    classifications[index].IsAdverse && classifications[index].IsAboutSubject ? "Yes" : "No",
                ]),
                "No publication mentions the subject.");

        return new SourceScrapeResult
        {
            HasMatches = findings.Count > 0,
            MatchCount = findings.Count,
            Summary = summary,
            PayloadSchemaVersion = PayloadSchemaVersion,
            Payload = SourceScrapeResult.ToPayload(payload),
            Findings = findings,
            Evidences = [new CapturedEvidence(EvidenceKinds.Html, report.ToBytes())],
        };
    }

    internal static GobPePublication? ParseResult(JsonElement item)
    {
        var title = item.TextOrNull("name_with_parent");
        var link = item.TextOrNull("url") is { } html ? HrefPattern().Match(html) : null;
        if (title is null || link is null || !link.Success)
        {
            return null;
        }

        var excerpt = item.TextOrNull("content") is { } content ? WebUtility.HtmlDecode(TagPattern().Replace(content, string.Empty)).Trim() : null;
        return new GobPePublication(
            item.TextOrNull("id") ?? link.Groups[1].Value,
            WebUtility.HtmlDecode(title).Trim(),
            link.Groups[1].Value,
            item.TextOrNull("content_sub_title_card"),
            item.TextOrNull("group_type"),
            ParseDate(item.TextOrNull("publication")),
            excerpt);
    }

    internal static DateOnly? ParseDate(string? text)
    {
        var match = text is null ? null : SpanishDatePattern().Match(text);
        return match is { Success: true }
            && Months.TryGetValue(match.Groups[2].Value, out var month)
            && int.TryParse(match.Groups[1].Value, CultureInfo.InvariantCulture, out var day)
            && int.TryParse(match.Groups[3].Value, CultureInfo.InvariantCulture, out var year)
            && day >= 1 && day <= DateTime.DaysInMonth(year, month)
                ? new DateOnly(year, month, day)
                : null;
    }

    private async Task<(List<GobPePublication> Publications, int Total)> FetchAsync(HttpClient client, string baseUrl, string term, int maxPages, CancellationToken cancellationToken)
    {
        var publications = new List<GobPePublication>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var total = 0;
        for (var page = 1; page <= maxPages; page++)
        {
            var uri = new Uri($"{baseUrl}/busquedas.json?term={Uri.EscapeDataString(term)}&page={page}");
            var response = await SourceHttp.GetTextAsync(client, uri, SourceName, cancellationToken);
            JsonDocument document;
            try
            {
                document = JsonDocument.Parse(response.Content);
            }
            catch (JsonException exception)
            {
                throw new SourceException(SearchErrorCodes.ParseError, $"gob.pe did not respond with valid JSON: {exception.Message}", retryable: true, exception);
            }

            using (document)
            {
                if (!document.RootElement.TryGetProperty("data", out var data)
                    || !data.TryGetProperty("attributes", out var attributes)
                    || !attributes.TryGetProperty("results", out var results)
                    || results.ValueKind != JsonValueKind.Array)
                {
                    throw new SourceException(SearchErrorCodes.ParseError, "gob.pe responded without the results list.", retryable: true);
                }

                total = attributes.TryGetProperty("total_count", out var count) && count.TryGetInt32(out var parsed) ? parsed : total;
                var added = 0;
                foreach (var result in results.EnumerateArray())
                {
                    if (ParseResult(result) is { } publication && seen.Add(publication.Id))
                    {
                        publications.Add(publication);
                        added++;
                    }
                }

                if (added == 0 || results.GetArrayLength() < PageSize || publications.Count >= total)
                {
                    break;
                }
            }
        }

        return (publications, total);
    }

    /// <summary>The classification key and the classification of each publication of a previous payload, for <see cref="ReusingRiskClassifier"/>.</summary>
    internal static IEnumerable<(string? Key, RiskClassification? Classification)> ReadClassifications(JsonElement payload) =>
        payload.ValueKind != JsonValueKind.Object || !payload.TryGetProperty("publications", out var publications) || publications.ValueKind != JsonValueKind.Array
            ? []
            : publications.EnumerateArray().Select(publication => (
            publication.TextOrNull("classificationKey"),
            publication.TryGetProperty("classification", out var classification) && classification.ValueKind == JsonValueKind.Object
                ? classification.Deserialize<AdverseMediaClassificationPayload>(ContractJson.Options)?.ToClassification()
                : null));

    /// <summary>Classifies a publication; also returns the key of the classification, stored in the payload so a later search can reuse it.</summary>
    private async Task<(RiskClassification Classification, string Key)> ClassifyAsync(SourceQuery query, IRiskClassifier reusing, GobPePublication publication, SubjectMentions mentions, CancellationToken cancellationToken)
    {
        var subject = query.Subject;
        var request = new RiskClassificationRequest
        {
            ScreeningDate = DateOnly.FromDateTime(query.RequestedAt.UtcDateTime),
            Subject = new ClassificationSubject(subject.Name, subject.Type, subject.Country, subject.TaxId),
            Article = new ClassificationArticle
            {
                Title = publication.Title,
                Outlet = publication.Institution,
                PublishedAt = publication.PublishedOn is { } date ? new DateTimeOffset(date.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero) : null,
                Url = publication.Url(query.Settings.GetString("baseUrl", DefaultBaseUrl).TrimEnd('/')),
                Language = "es",
                Snippets = mentions.Snippets.Count > 0 ? mentions.Snippets : publication.Excerpt is { } excerpt ? [excerpt] : [],
            },
            Categories = query.RiskTaxonomy,
        };
        var key = ClassificationKey.Compute(request, reusing.Version);

        try
        {
            return (await reusing.ClassifyAsync(request, cancellationToken), key);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogClassifierFailed(logger, classifier.Version, exception);
            return (TaxonomyRiskClassifier.Classify(request, ClassifierError), key);
        }
    }

    /// <summary>One finding per category of the fact; the description names every agency that published it.</summary>
    private static IEnumerable<FindingMessage> ToFindings(IReadOnlyList<(GobPePublication Publication, RiskClassification Classification)> group, IReadOnlyList<RiskCategoryAssessment> merged, string searchName, string baseUrl)
    {
        var (publication, classification) = group[0];
        var institutions = string.Join(", ", group.Select(item => item.Publication.Institution).OfType<string>().Distinct(StringComparer.Ordinal));
        var institution = institutions.Length == 0 ? string.Empty : institutions + ": ";
        var eventDate = classification.EventDate ?? publication.PublishedOn;
        IEnumerable<RiskCategoryAssessment?> categories = merged.Count == 0 ? [null] : merged.Cast<RiskCategoryAssessment?>();
        return categories.Select(category => new FindingMessage
        {
            FindingType = FindingTypes.AdverseMedia,
            RiskCategory = category?.Code,
            Severity = category?.Severity,
            Criterion = category?.Criterion,
            Involvement = classification.Involvement,
            ClassifierVersion = classification.ClassifierVersion,
            Relevance = classification.Relevance,
            MatchedName = searchName,
            Description = $"gob.pe – {institution}{publication.Title}",
            EventDate = eventDate,
            Url = publication.Url(baseUrl),
        });
    }

    private static string Summarize(string name, int total, int mentioning, int adverse, int conduct) =>
        total == 0
            ? $"{SourceName} has no publications for '{name}'."
            : adverse > 0
                ? $"{SourceName}: {mentioning} publication(s) mention '{name}' (of {total} results); {conduct} adverse conduct fact(s) and {adverse - conduct} government/PEP link(s)."
                : $"{SourceName}: {mentioning} publication(s) mention '{name}' (of {total} results); none is adverse.";

    [LoggerMessage(Level = LogLevel.Warning, Message = "The risk classifier {Classifier} failed on a gob.pe publication; the taxonomy classifier was used")]
    private static partial void LogClassifierFailed(ILogger logger, string classifier, Exception exception);

    [GeneratedRegex("href=\"([^\"]+)\"", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex HrefPattern();

    [GeneratedRegex("<[^>]+>", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex TagPattern();

    [GeneratedRegex(@"(\d{1,2})\s+de\s+([a-záéíóú]+)\s+de\s+(\d{4})", RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 1000)]
    private static partial Regex SpanishDatePattern();
}
