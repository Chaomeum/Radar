using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Radar.Contracts;
using Radar.Sources.Classification;
using Radar.Sources.Findings;
using Radar.Sources.Matching;
using Radar.Sources.Web;

namespace Radar.Sources.AdverseMedia;

/// <summary>
/// Adverse media (<c>AM</c>). It searches the name of the subject in Bing News and Google News, without keywords, in the editions of
/// its country and language; downloads each article and keeps only the sentences that mention the subject; and lets
/// <see cref="IRiskClassifier"/> decide by meaning whether the article is about the subject and adverse.
/// </summary>
/// <remarks>
/// Settings: <c>baseUrl</c>, <c>googleBaseUrl</c>, <c>providers</c> (<c>bing</c>, <c>google</c>; both by default), <c>editions</c> (see <see cref="NewsEdition"/>), <c>maxPages</c> (4), <c>fullText</c> (true),
/// <c>lookbackDays</c> (365), <c>googleWindowDays</c> (92: Google News is asked once per window of the lookback, at most
/// <see cref="NewsDateWindows.MaxWindows"/>; 0 asks once without dates), <c>maxArticles</c> (60), <c>maxClassifications</c> (30),
/// <c>classificationConcurrency</c> (4), <c>minMentionScore</c> (0.5), <c>minRelevance</c> (0.6) and
/// <c>maxFindings</c> (20 adverse facts; syndicated copies count once and each fact gives a finding per category).
/// The link of each item of the RSS carries the address of the article in its <c>url</c> parameter, and its
/// description an excerpt, used instead of the text when the page cannot be downloaded (paywall, anti-bot, not HTML).
/// Articles whose title, excerpt and text do not mention the subject are discarded without calling the classifier.
/// </remarks>
public sealed partial class AdverseMediaScraper : ISourceScraper
{
    public const string Code = "AM";
    public const string DefaultBaseUrl = "https://www.bing.com";
    public const string DefaultGoogleBaseUrl = "https://news.google.com";

    private const string SourceName = "News providers";
    private const string ClassifierError = "classifier_error";

    /// <summary>Sites of official news searched on their own, by country: Google News buries them under the press.</summary>
    private static readonly Dictionary<string, string> OfficialSites = new(StringComparer.OrdinalIgnoreCase) { ["PE"] = "gob.pe" };

    private const int ResolveConcurrency = 6;

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly SafeWebFetcher _webFetcher;
    private readonly IRiskClassifier _classifier;
    private readonly GoogleNewsUrlResolver _googleResolver;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<AdverseMediaScraper> _logger;

    public AdverseMediaScraper(
        IHttpClientFactory httpClientFactory,
        SafeWebFetcher webFetcher,
        IRiskClassifier classifier,
        GoogleNewsUrlResolver googleResolver,
        TimeProvider timeProvider,
        ILogger<AdverseMediaScraper> logger)
    {
        _httpClientFactory = httpClientFactory;
        _webFetcher = webFetcher;
        _classifier = classifier;
        _googleResolver = googleResolver;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public string SourceCode => Code;

    public async Task<SourceScrapeResult> SearchAsync(SourceQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (query.RiskTaxonomy.Count == 0)
        {
            throw new SourceException(SearchErrorCodes.WorkerError, "The adverse media search arrived without the risk taxonomy.", retryable: false);
        }

        var options = Options.From(query.Settings);
        var subject = query.Subject;
        var searchName = NameNormalizer.DisplayCore(subject.Name, subject.Type);
        var queries = SearchQueries(searchName, subject.Type);
        var editions = options.Editions.Where(edition => edition.AppliesTo(subject.Country)).ToList();
        if (editions.Count == 0)
        {
            throw new SourceException(SearchErrorCodes.WorkerError, "No configured news edition applies to the country of the subject.", retryable: false);
        }

        var client = _httpClientFactory.CreateClient(SourceHttp.ClientName);
        var now = _timeProvider.GetUtcNow();
        var windows = NewsDateWindows.Split(DateOnly.FromDateTime(now.UtcDateTime), options.LookbackDays, options.GoogleWindowDays);
        var requests = options.Providers.SelectMany(provider => editions.SelectMany(edition => ProviderQueries(provider, edition, queries, searchName, subject.Type)
            .SelectMany(q => provider == NewsProviders.Google && windows.Count > 0 ? windows.Select(window => NewsDateWindows.GoogleQuery(q, window)) : [q])
            .Select(q => (provider, edition, q))));
        var fetched = await Task.WhenAll(requests.Select((request, index) => FetchEditionAsync(client, index + 1, request.provider, request.edition, options, request.q, cancellationToken)));
        if (fetched.All(edition => edition.ErrorCode is not null))
        {
            var errorCode = fetched.Any(edition => edition.ErrorCode == SearchErrorCodes.RateLimited) ? SearchErrorCodes.RateLimited : SearchErrorCodes.SourceUnavailable;
            throw new SourceException(errorCode, $"Could not query {SourceName}: {string.Join(" | ", fetched.Select(edition => edition.Error))}", retryable: true)
            {
                RetryAfter = fetched.Max(edition => edition.RetryAfter),
                Fault = (fetched.FirstOrDefault(edition => edition.ErrorCode == errorCode && edition.Fault is not null) ?? fetched.FirstOrDefault(edition => edition.Fault is not null))?.Fault,
            };
        }

        var since = now.AddDays(-options.LookbackDays);
        var eligible = NewsDateWindows.Interleave(
                NewsDeduplicator.Merge(fetched.SelectMany(edition => edition.Articles)
                    .Where(article => article.PublishedAt is not { } published || published >= since))
                    .Select(article => (Article: article, Score: SubjectMentionScorer.Find(subject.Name, subject.Type, Excerpt(article), options.MinMentionScore).Score))
                    .OrderByDescending(item => item.Score)
                    .ThenByDescending(item => item.Article.PublishedAt ?? DateTimeOffset.MinValue)
                    .ThenBy(item => NewsDeduplicator.UrlKey(item.Article.ResolvedUrl ?? item.Article.Link), StringComparer.Ordinal),
                windows,
                item => item.Article.PublishedAt,
                item => item.Score >= options.MinMentionScore)
            .Select(item => item.Article)
            .ToList();
        var candidates = eligible.Take(options.MaxArticles).ToList();
        var resolver = ReusingLinkResolver.For(query, AdverseMediaPayload.SchemaVersion, ReadResolutions, _logger);
        var resolved = await ResolveGoogleLinksAsync(client, options, candidates, resolver, cancellationToken);
        var screened = NewsDeduplicator.Merge(resolved)
            .Select(article => new ScreenedArticle(
                article,
                fetched[article.Appearances[0].Edition - 1].Edition,
                SubjectMentionScorer.Find(subject.Name, subject.Type, Excerpt(article), options.MinMentionScore)))
            .ToList();

        var ranked = NewsDateWindows.Interleave(
                screened
                    .OrderByDescending(article => article.Excerpt.Score)
                    .ThenByDescending(article => article.Article.PublishedAt ?? DateTimeOffset.MinValue)
                    .ThenBy(article => NewsDeduplicator.UrlKey(article.Url), StringComparer.Ordinal),
                windows,
                article => article.Article.PublishedAt,
                article => article.Excerpt.Score >= options.MinMentionScore)
            .ToList();
        var classifier = ReusingRiskClassifier.For(_classifier, query, AdverseMediaPayload.SchemaVersion, ReadClassifications, _logger);
        foreach (var article in ranked.Skip(options.MaxClassifications))
        {
            article.DiscardReason = AdverseMediaDiscardReasons.ClassificationLimit;
        }

        await Parallel.ForEachAsync(
            ranked.Take(options.MaxClassifications),
            new ParallelOptions { MaxDegreeOfParallelism = options.ClassificationConcurrency, CancellationToken = cancellationToken },
            (article, token) => new ValueTask(ReviewAsync(article, query, options, classifier, token)));

        // Syndicated copies of an article are one fact (ADR 0015): the most severe copy represents the group.
        var groups = FactGroups.ByUrlOrTitleNearDate(
                screened
                    .Where(article => AdverseFacts.IsFinding(article.Classification, options.MinRelevance))
                    .OrderByDescending(article => Severities.Rank(article.Classification!.MostSevere?.Severity))
                    .ThenByDescending(article => article.Classification!.Relevance)
                    .ThenByDescending(article => article.Article.PublishedAt ?? DateTimeOffset.MinValue)
                    .ThenBy(article => NewsDeduplicator.UrlKey(article.Url), StringComparer.Ordinal),
                article => article.Url,
                article => article.Article.Title,
                article => article.Article.PublishedAt)
            .ToList();
        var adverseFacts = groups.Take(options.MaxFindings).ToList();
        var adverse = adverseFacts.Select(group => group[0]).ToList();
        foreach (var article in adverseFacts.SelectMany(group => group))
        {
            article.IsFinding = true;
        }

        var facts = adverseFacts.Select(ToFact).ToList();

        var categoryNames = query.RiskTaxonomy.ToDictionary(category => category.Code, category => category.Name, StringComparer.OrdinalIgnoreCase);
        var payload = new AdverseMediaPayload
        {
            CoverageKey = NewsCoverageKey.Compute(query.Source.Settings, query.RiskTaxonomy),
            Provider = string.Join('+', options.Providers.Select(provider => provider == NewsProviders.Google ? "GoogleNewsRss" : "BingNewsRss")),
            Query = string.Join(" | ", queries),
            Subject = new AdverseMediaSubjectPayload(subject.Name, searchName, subject.Type, subject.Country),
            Settings = new AdverseMediaSettingsPayload
            {
                MaxPages = options.MaxPages,
                FullText = options.FullText,
                LookbackDays = options.LookbackDays,
                GoogleWindowDays = options.GoogleWindowDays,
                MaxArticles = options.MaxArticles,
                MaxClassifications = options.MaxClassifications,
                MinMentionScore = options.MinMentionScore,
                MinRelevance = options.MinRelevance,
                MaxFindings = options.MaxFindings,
            },
            Classifier = _classifier.Version,
            Editions =
            [
                .. fetched.Select(edition => new AdverseMediaEditionPayload(
                    edition.Edition.Country,
                    edition.Edition.Market,
                    edition.Edition.Language,
                    edition.Uri.AbsoluteUri,
                    edition.Pages,
                    edition.Articles.Count,
                    edition.Error,
                    edition.Provider,
                    edition.ErrorCode)),
            ],
            IsPartial = fetched.Any(edition => edition.Error is not null),
            BeyondArticleLimit = eligible.Count - candidates.Count,
            BeyondClassificationLimit = Math.Max(0, ranked.Count - options.MaxClassifications),
            BeyondFindingLimit = groups.Count - adverseFacts.Count,
            ArticlesFound = screened.Count,
            ArticlesDiscarded = screened.Count(article => article.DiscardReason is not null),
            ArticlesDownloaded = screened.Count(article => article.FinalUrl is not null),
            ArticlesClassified = screened.Count(article => article.Classification is not null),
            AdverseCount = adverse.Count,
            ConductCount = facts.Count(fact => fact.IsConduct),
            GovernmentLinkCount = facts.Count(fact => !fact.IsConduct),
            Facts = facts,
            Articles = [.. screened.Select(ToPayload)],
            RetrievedAt = now,
        };

        var evidences = new List<CapturedEvidence> { new(EvidenceKinds.Html, AdverseMediaReport.Build(payload, categoryNames, now).ToBytes()) };
        evidences.AddRange(adverseFacts
            .SelectMany(group => group)
            .Where(article => article.Page is not null)
            .Select(article => new CapturedEvidence(EvidenceKinds.Html, article.Page!, article.FinalUrl)));

        return new SourceScrapeResult
        {
            HasMatches = adverse.Count > 0,
            MatchCount = adverse.Count,
            Summary = Summarize(payload, adverse, categoryNames),
            PayloadSchemaVersion = AdverseMediaPayload.SchemaVersion,
            Payload = SourceScrapeResult.ToPayload(payload),
            Findings = [.. adverseFacts.SelectMany(group => ToFindings(group, searchName))],
            Evidences = evidences,
            IsPartial = payload.IsPartial,
        };
    }

    /// <summary>
    /// The name of a company between quotes (without its legal form), and the names of a person without quotes, because
    /// the press does not always write them in the order received (e.g. "SURNAMES NAMES").
    /// </summary>
    internal static string SearchQuery(string searchName, SubjectType type)
    {
        var name = searchName.Replace("\"", string.Empty, StringComparison.Ordinal).Trim();
        return type == SubjectType.Company ? $"\"{name}\"" : name;
    }

    /// <summary>
    /// The queries of a subject. A company with several words is also searched without quotes, because the press often
    /// writes only part of the name or the name of its group (e.g. "Mainstream Renewable Power" for "Andes Mainstream").
    /// The mention score and the classifier discard what is not about the subject.
    /// </summary>
    internal static IReadOnlyList<string> SearchQueries(string searchName, SubjectType type)
    {
        var exact = SearchQuery(searchName, type);
        var loose = exact.Replace("\"", string.Empty, StringComparison.Ordinal);
        return type == SubjectType.Company && loose.Contains(' ', StringComparison.Ordinal) ? [exact, loose] : [exact];
    }

    private static string Excerpt(NewsArticle article) =>
        article.Description is null ? article.Title : article.Title + "\n" + article.Description;

    /// <summary>
    /// The queries of a provider for an edition. Google News also gets each query restricted to the official news site of
    /// the country (e.g. <c>site:gob.pe</c>), where the press is not the only place that reports a case.
    /// </summary>
    private static IEnumerable<string> ProviderQueries(string provider, NewsEdition edition, IReadOnlyList<string> queries, string searchName, SubjectType type)
    {
        foreach (var query in queries)
        {
            yield return query;
        }

        if (provider == NewsProviders.Google && edition.Country is { } country && OfficialSites.TryGetValue(country, out var site))
        {
            yield return $"{SearchQuery(searchName, type)} site:{site}";
        }
    }

    /// <summary>
    /// Resolves the address of the Google News articles, a few at a time, reusing the ones the previous result resolved for
    /// the same link; the ones that cannot be resolved keep only their title.
    /// </summary>
    private async Task<List<NewsArticle>> ResolveGoogleLinksAsync(HttpClient client, Options options, List<NewsArticle> articles, ReusingLinkResolver resolver, CancellationToken cancellationToken)
    {
        var resolved = new NewsArticle[articles.Count];
        await Parallel.ForEachAsync(
            Enumerable.Range(0, articles.Count),
            new ParallelOptions { MaxDegreeOfParallelism = ResolveConcurrency, CancellationToken = cancellationToken },
            async (index, token) =>
            {
                var article = articles[index];
                resolved[index] = article.ResolvedUrl is null && article.Providers.Contains(NewsProviders.Google)
                    ? article with { ResolvedUrl = await resolver.ResolveAsync(article.Link, live => _googleResolver.ResolveAsync(client, options.GoogleBaseUri, article.Link, live), token) }
                    : article;
            });
        return [.. resolved];
    }

    /// <summary>The link and the resolved address of each article of a previous payload, for <see cref="ReusingLinkResolver"/>.</summary>
    internal static IEnumerable<(string? Link, string? ResolvedUrl)> ReadResolutions(JsonElement payload) =>
        payload.ValueKind != JsonValueKind.Object || !payload.TryGetProperty("articles", out var articles) || articles.ValueKind != JsonValueKind.Array
            ? []
            : articles.EnumerateArray().Select(article => (article.TextOrNull("url"), article.TextOrNull("resolvedUrl")));

    /// <summary>The classification key and the classification of each article of a previous payload, for <see cref="ReusingRiskClassifier"/>.</summary>
    internal static IEnumerable<(string? Key, RiskClassification? Classification)> ReadClassifications(JsonElement payload) =>
        (payload.Deserialize<AdverseMediaPayload>(ContractJson.Options)?.Articles ?? [])
            .Select(article => (article.ClassificationKey, article.Classification?.ToClassification()));

    private async Task ReviewAsync(ScreenedArticle article, SourceQuery query, Options options, IRiskClassifier classifier, CancellationToken cancellationToken)
    {
        var body = options.FullText
            ? await ReadArticleAsync(article, query.Subject, options.MinMentionScore, cancellationToken)
            : SubjectMentions.None;

        article.MentionScore = Math.Max(article.Excerpt.Score, body.Score);
        if (article.MentionScore < options.MinMentionScore)
        {
            article.DiscardReason = AdverseMediaDiscardReasons.SubjectNotMentioned;
            article.Page = null;
            return;
        }

        if (body.Snippets.Count > 0)
        {
            article.TextSource = AdverseMediaTextSources.Full;
            article.Snippets = body.Snippets;
        }
        else
        {
            article.TextSource = AdverseMediaTextSources.Excerpt;
            article.Snippets = article.Article.Description is { } description
                ? [SubjectMentionScorer.Shorten(description, SubjectMentionScorer.MaxSnippetLength)]
                : [];
            if (article.FinalUrl is not null)
            {
                article.FetchError = AdverseMediaTextSources.SubjectNotInText;
            }
        }

        article.Language = TextLanguage.Detect([article.Article.Title, article.Article.Description, .. article.Snippets]) ?? article.Language;
        article.Classification = await ClassifyAsync(article, query, classifier, cancellationToken);
        if (!AdverseFacts.IsFinding(article.Classification, options.MinRelevance))
        {
            article.Page = null;
        }
    }

    private async Task<SubjectMentions> ReadArticleAsync(ScreenedArticle article, SubjectDescriptor subject, decimal minMentionScore, CancellationToken cancellationToken)
    {
        if (!Uri.TryCreate(article.Article.ResolvedUrl, UriKind.Absolute, out var uri))
        {
            article.FetchError = WebFetchErrors.InvalidUrl;
            return SubjectMentions.None;
        }

        var page = await _webFetcher.FetchAsync(uri, cancellationToken);
        if (!page.Succeeded)
        {
            LogArticleNotDownloaded(_logger, uri.Host, page.Error);
            article.FetchError = page.Error;
            return SubjectMentions.None;
        }

        article.FinalUrl = page.FinalUri.AbsoluteUri;
        article.Page = page.Content;
        return SubjectMentionScorer.Find(subject.Name, subject.Type, HtmlTextExtractor.ExtractText(page.Html), minMentionScore);
    }

    private async Task<RiskClassification> ClassifyAsync(ScreenedArticle article, SourceQuery query, IRiskClassifier classifier, CancellationToken cancellationToken)
    {
        var subject = query.Subject;
        var request = new RiskClassificationRequest
        {
            ScreeningDate = DateOnly.FromDateTime(query.RequestedAt.UtcDateTime),
            Subject = new ClassificationSubject(subject.Name, subject.Type, subject.Country, subject.TaxId),
            Article = new ClassificationArticle
            {
                Title = article.Article.Title,
                Outlet = article.Article.Outlet,
                PublishedAt = article.Article.PublishedAt,
                Url = article.Url,
                Language = article.Language,
                Snippets = article.Snippets,
            },
            Categories = query.RiskTaxonomy,
        };
        article.ClassificationKey = ClassificationKey.Compute(request, classifier.Version);

        RiskClassification result;
        try
        {
            result = await classifier.ClassifyAsync(request, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogClassifierFailed(_logger, _classifier.Version, exception);
            result = TaxonomyRiskClassifier.Classify(request, ClassifierError);
        }

        article.ContextReviewReason = NewsContext.ReviewReason(request, result);
        if (article.ContextReviewReason is not { } reason)
        {
            return result;
        }

        // A contextual decision must not be replayed as raw classifier output.
        article.ClassificationKey = null;
        return result with
        {
            Involvement = Involvements.Mentioned,
            IsAdverse = false,
            Categories = [.. result.Categories.Where(category => category.Code == AdverseFacts.GovernmentLinkCategory)],
            Summary = TextLanguage.ExplainReview(reason),
        };
    }

    private async Task<FetchedEdition> FetchEditionAsync(HttpClient client, int editionNumber, string provider, NewsEdition edition, Options options, string searchQuery, CancellationToken cancellationToken)
    {
        var google = provider == NewsProviders.Google;
        var firstUri = google ? edition.GoogleSearchUri(options.GoogleBaseUri, searchQuery) : edition.SearchUri(options.BaseUri, searchQuery);
        var articles = new List<NewsArticle>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var pages = 0;
        var first = 1;
        try
        {
            while (pages < (google ? 1 : options.MaxPages))
            {
                var uri = pages == 0 ? firstUri : edition.SearchUri(options.BaseUri, searchQuery, first);
                var response = await SourceHttp.GetTextAsync(client, uri, NewsProviders.DisplayName(provider), cancellationToken);
                var page = google ? GoogleNewsRssParser.Parse(response.Content) : BingNewsRssParser.Parse(response.Content);
                pages++;

                var added = 0;
                for (var i = 0; i < page.Count; i++)
                {
                    var article = page[i];
                    articles.Add(article with { Providers = [provider], Appearances = [new(editionNumber, pages, i + 1)] });
                    if (seen.Add(NewsDeduplicator.UrlKey(article.ResolvedUrl ?? article.Link)))
                    {
                        added++;
                    }
                }

                if (page.Count == 0 || added == 0)
                {
                    break;
                }

                first += page.Count;
            }

            return new FetchedEdition(provider, edition, firstUri, pages, articles, null, null);
        }
        catch (SourceException exception)
        {
            LogEditionFailed(_logger, provider, edition.Market, pages + 1, exception.ErrorCode, exception.Message);
            return pages == 0
                ? new FetchedEdition(provider, edition, firstUri, 0, [], exception.ErrorCode, exception.Message) { RetryAfter = exception.RetryAfter, Fault = exception.Fault }
                : new FetchedEdition(provider, edition, firstUri, pages, articles, null, $"Page {(pages + 1).ToString(CultureInfo.InvariantCulture)}: {exception.Message}");
        }
    }

    private static AdverseMediaArticlePayload ToPayload(ScreenedArticle article) => new()
    {
        Title = article.Article.Title,
        Outlet = article.Article.Outlet,
        OutletUrl = article.Article.OutletUrl,
        Url = article.Article.Link,
        ResolvedUrl = article.Article.ResolvedUrl,
        Providers = article.Article.Providers,
        Appearances = article.Article.Appearances,
        FinalUrl = article.FinalUrl,
        PublishedAt = article.Article.PublishedAt,
        Language = article.Language,
        Description = article.Article.Description,
        MentionScore = article.MentionScore,
        DiscardReason = article.DiscardReason,
        TextSource = article.TextSource,
        FetchError = article.FetchError,
        Snippets = article.Snippets,
        Classification = article.Classification is null ? null : AdverseMediaClassificationPayload.From(article.Classification),
        ClassificationKey = article.Classification is null ? null : article.ClassificationKey,
        ContextReviewReason = article.ContextReviewReason,
        IsFinding = article.IsFinding,
    };

    private static AdverseMediaFactPayload ToFact(IReadOnlyList<ScreenedArticle> group)
    {
        var categories = AdverseFacts.MergeCategories(group.Select(article => article.Classification!));
        return new AdverseMediaFactPayload
        {
            Title = group[0].Article.Title,
            PublishedAt = group[0].Article.PublishedAt,
            Urls = [.. group.Select(article => article.Url).Distinct(StringComparer.Ordinal)],
            Categories = [.. categories.Select(category => new AdverseMediaFactCategoryPayload(category.Code, category.Severity))],
            IsConduct = AdverseFacts.IsConduct(categories),
        };
    }

    /// <summary>One finding per category of the fact (the categories of all its articles), the most severe first.</summary>
    private static IEnumerable<FindingMessage> ToFindings(IReadOnlyList<ScreenedArticle> group, string searchName)
    {
        var article = group[0];
        var classification = article.Classification!;
        var outlet = article.Article.Outlet is null ? string.Empty : article.Article.Outlet + ": ";
        var eventDate = classification.EventDate
            ?? (article.Article.PublishedAt is { } published ? DateOnly.FromDateTime(published.UtcDateTime) : null);
        var merged = AdverseFacts.MergeCategories(group.Select(item => item.Classification!));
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
            Description = outlet + article.Article.Title,
            EventDate = eventDate,
            Url = article.Url,
        });
    }

    private static string Summarize(AdverseMediaPayload payload, List<ScreenedArticle> adverse, Dictionary<string, string> names) =>
        SummarizeArticles(payload, adverse, names) + PartialNote(payload);

    /// <summary>Says how many news queries failed, so an empty or short result is not read as complete.</summary>
    private static string PartialNote(AdverseMediaPayload payload)
    {
        if (!payload.IsPartial)
        {
            return string.Empty;
        }

        var failed = payload.Editions.Where(edition => edition.Error is not null).ToList();
        var providers = string.Join(", ", failed.Select(edition => NewsProviders.DisplayName(edition.Provider)).Distinct());
        return $" Partial result: {failed.Count} of {payload.Editions.Count} news queries failed ({providers}).";
    }

    private static string SummarizeArticles(AdverseMediaPayload payload, List<ScreenedArticle> adverse, Dictionary<string, string> names)
    {
        var name = payload.Subject.SearchName;
        if (payload.ArticlesFound == 0)
        {
            return $"{SourceName} returned no news that mention '{name}'.";
        }

        var reviewed = payload.ArticlesFound == 1 ? "1 article reviewed" : $"{payload.ArticlesFound} articles reviewed";
        if (adverse.Count == 0 && payload.RequiresContextReview)
        {
            return $"{reviewed}. Review the subject’s role and case status before drawing conclusions.";
        }

        if (adverse.Count == 0)
        {
            return $"No adverse media about '{name}': {reviewed}, none classified as adverse ({payload.Classifier}).";
        }

        var top = adverse[0];
        var category = top.Classification!.MostSevere is { } mostSevere ? names.GetValueOrDefault(mostSevere.Code, mostSevere.Code) : "risk";
        var count = payload.AdverseCount == 1 ? "1 adverse fact" : $"{payload.AdverseCount} adverse facts";
        var links = payload.GovernmentLinkCount > 0 ? $" ({payload.ConductCount} conduct, {payload.GovernmentLinkCount} government/PEP link)" : string.Empty;
        return $"{count}{links} about '{name}' ({reviewed}). Main one: {category} – {top.Article.Outlet ?? SourceName}: {top.Article.Title}.";
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "{Provider} edition {Market} failed on page {Page} with {ErrorCode}: {Reason}")]
    private static partial void LogEditionFailed(ILogger logger, string provider, string market, int page, string errorCode, string reason);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Article of {Host} not downloaded: {Error}")]
    private static partial void LogArticleNotDownloaded(ILogger logger, string host, string error);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Classifier {Classifier} failed; the taxonomy classifier was used instead.")]
    private static partial void LogClassifierFailed(ILogger logger, string classifier, Exception exception);

    private sealed record FetchedEdition(string Provider, NewsEdition Edition, Uri Uri, int Pages, IReadOnlyList<NewsArticle> Articles, string? ErrorCode, string? Error)
    {
        public TimeSpan? RetryAfter { get; init; }

        public SourceFault? Fault { get; init; }
    }

    private sealed class ScreenedArticle(NewsArticle article, NewsEdition edition, SubjectMentions excerpt)
    {
        public NewsArticle Article { get; } = article;
        public NewsEdition Edition { get; } = edition;

        /// <summary>The mention of the subject in the title and the excerpt.</summary>
        public SubjectMentions Excerpt { get; } = excerpt;

        /// <summary>The language of the title and the excerpt (then also of the fragments) or, if unclear, the one of the edition.</summary>
        public string Language { get; set; } = TextLanguage.Detect([article.Title, article.Description]) ?? edition.Language;

        public string Url => Article.ResolvedUrl ?? Article.Link;
        public decimal MentionScore { get; set; } = excerpt.Score;
        public string? DiscardReason { get; set; }
        public string? TextSource { get; set; }
        public string? FetchError { get; set; }
        public string? FinalUrl { get; set; }

        /// <summary>The downloaded page, kept only while the article may become a finding.</summary>
        public byte[]? Page { get; set; }

        public IReadOnlyList<string> Snippets { get; set; } = [];
        public RiskClassification? Classification { get; set; }
        public string? ClassificationKey { get; set; }
        public string? ContextReviewReason { get; set; }
        public bool IsFinding { get; set; }
    }

    private sealed record Options
    {
        public required Uri BaseUri { get; init; }
        public required Uri GoogleBaseUri { get; init; }
        public required IReadOnlyList<string> Providers { get; init; }
        public required IReadOnlyList<NewsEdition> Editions { get; init; }
        public required int MaxPages { get; init; }
        public required bool FullText { get; init; }
        public required int LookbackDays { get; init; }
        public required int GoogleWindowDays { get; init; }
        public required int MaxArticles { get; init; }
        public required int MaxClassifications { get; init; }
        public required int ClassificationConcurrency { get; init; }
        public required decimal MinMentionScore { get; init; }
        public required decimal MinRelevance { get; init; }
        public required int MaxFindings { get; init; }

        private static IReadOnlyList<string> ReadProviders(SourceSettings settings)
        {
            var configured = settings.GetObject<List<string>>("providers")?
                .Select(provider => provider.Trim().ToLowerInvariant())
                .Where(provider => provider is NewsProviders.Bing or NewsProviders.Google)
                .Distinct()
                .ToList();
            return configured is { Count: > 0 } ? configured : NewsProviders.Defaults;
        }

        public static Options From(SourceSettings settings)
        {
            var baseUrl = settings.GetString("baseUrl", DefaultBaseUrl);
            if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var baseUri))
            {
                throw new SourceException(SearchErrorCodes.WorkerError, $"The baseUrl setting of {Code} is not a valid URL.", retryable: false);
            }

            var googleBaseUrl = settings.GetString("googleBaseUrl", DefaultGoogleBaseUrl);
            if (!Uri.TryCreate(googleBaseUrl, UriKind.Absolute, out var googleBaseUri))
            {
                throw new SourceException(SearchErrorCodes.WorkerError, $"The googleBaseUrl setting of {Code} is not a valid URL.", retryable: false);
            }

            IReadOnlyList<NewsEdition>? editions;
            try
            {
                editions = settings.GetObject<List<NewsEdition>>("editions");
            }
            catch (JsonException exception)
            {
                throw new SourceException(SearchErrorCodes.WorkerError, $"The editions setting of {Code} is not valid: {exception.Message}", retryable: false, exception);
            }

            return new Options
            {
                BaseUri = baseUri,
                GoogleBaseUri = googleBaseUri,
                Providers = ReadProviders(settings),
                Editions = editions is { Count: > 0 } ? editions : NewsEdition.Defaults,
                MaxPages = Math.Clamp(settings.GetInt("maxPages", 4), 1, 10),
                FullText = settings.GetBool("fullText", true),
                LookbackDays = Math.Clamp(settings.GetInt("lookbackDays", 365), 1, 36500),
                GoogleWindowDays = Math.Clamp(settings.GetInt("googleWindowDays", 92), 0, 36500),
                MaxArticles = Math.Clamp(settings.GetInt("maxArticles", 60), 1, 100),
                MaxClassifications = Math.Clamp(settings.GetInt("maxClassifications", 30), 0, 100),
                ClassificationConcurrency = Math.Clamp(settings.GetInt("classificationConcurrency", 4), 1, 16),
                MinMentionScore = Math.Clamp(settings.GetDecimal("minMentionScore", 0.5m), 0m, 1m),
                MinRelevance = Math.Clamp(settings.GetDecimal("minRelevance", 0.6m), 0m, 1m),
                MaxFindings = Math.Clamp(settings.GetInt("maxFindings", 20), 1, 100),
            };
        }
    }
}
