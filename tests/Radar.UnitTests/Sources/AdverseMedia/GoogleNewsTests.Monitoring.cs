using System.Net;
using System.Text;
using System.Text.Json;
using Radar.Api.Monitoring;
using Radar.Api.Screening;
using Radar.Contracts;
using Radar.Sources;
using Radar.Sources.AdverseMedia;
using Radar.UnitTests.Support;

namespace Radar.UnitTests.Sources.AdverseMedia;

public sealed partial class GoogleNewsTests
{
    private const string SyntheticCompany = "Zetaficticia";
    private static readonly RiskCategoryDescriptor[] TestTaxonomy =
    [
        ClassificationRequests.Category(10, "TerrorismOrganizedCrime", "Crime", Severities.High, ("es", "narcotráfico")),
    ];

    [Fact]
    public async Task t05_news_result_identifies_the_configuration_without_copying_it_into_the_cache_key()
    {
        var first = await SearchBingAsync(Story(1, Now), 365);
        var repeat = await SearchBingAsync(Story(2, Now), 365);
        var longer = await SearchBingAsync(Story(1, Now), 3650);
        var limited = await SearchBingAsync(Story(1, Now), 365, articles: 10);
        var key = first.Payload.GetProperty("coverageKey").GetString();
        Assert.False(string.IsNullOrWhiteSpace(key));
        Assert.Equal(key, repeat.Payload.GetProperty("coverageKey").GetString());
        Assert.NotEqual(key, longer.Payload.GetProperty("coverageKey").GetString());
        Assert.NotEqual(key, limited.Payload.GetProperty("coverageKey").GetString());
    }

    [Fact]
    public async Task t05_worker_payload_is_reusable_by_the_planner_only_while_the_catalog_matches()
    {
        var source = CatalogSources.Am();
        source.Settings = WindowSettings("\"usesRiskTaxonomy\":true,\"providers\":[\"bing\"],\"lookbackDays\":365,");
        var wireSettings = ContractJson.Serialize(JsonSerializer.Deserialize<JsonElement>(source.Settings));
        var result = await RunAsync(new StubHandler(_ => Response(Story(1, Now))), wireSettings,
            new ManualTimeProvider(Now), SyntheticCompany, TestTaxonomy);
        var cache = new Dictionary<Guid, Guid> { [source.Id] = Guid.NewGuid() };
        var stored = ContractJson.Serialize(result.Payload);
        PlannedSearch Plan() => Assert.Single(SearchPlanner.Plan(SubjectType.Company, "PE", null, [source], cache, stored, TestTaxonomy));

        Assert.Single(result.Findings);
        Assert.Equal(cache[source.Id], Plan().CachedResultId);
        source.Settings = source.Settings.Replace("365", "3650", StringComparison.Ordinal);
        Assert.Null(Plan().CachedResultId);
    }

    [Fact]
    public async Task t01_distinct_tied_stories_are_stable_when_the_feed_is_reversed()
    {
        var stories = Enumerable.Range(1, 4).Select(id => Story(id, Now)).ToArray();
        var previous = await SearchBingAsync(string.Concat(stories), 365, articles: 3, classifications: 2, findings: 1);
        var current = await SearchBingAsync(string.Concat(stories.Reverse()), 365, articles: 3, classifications: 2, findings: 1);

        Assert.Equal(3, Details(previous).Articles.Count);
        Assert.Equal(2, Details(previous).ArticlesClassified);
        Assert.Single(previous.Findings);
        Assert.Equal(Details(previous).Articles.Select(a => (a.Url, a.IsFinding)), Details(current).Articles.Select(a => (a.Url, a.IsFinding)));
        Assert.Equal(previous.Findings.ToArray(), current.Findings.ToArray());
        Assert.Empty(Compare(previous, current).Changes);
    }

    [Fact]
    public async Task t12_seven_appearances_keep_five_articles_and_one_stable_finding()
    {
        var copies = new[] { 1, 2, 1, 3, 4, 5, 5 }
            .Select(id => Story(1, Now).Replace("/story/1", $"/story/{id}", StringComparison.Ordinal))
            .ToArray();
        var previous = await SearchBingAsync(string.Concat(copies), 365);
        var current = await SearchBingAsync(string.Concat(copies.Reverse()), 365);

        var urls = Assert.Single(Details(previous).Facts).Urls;
        Assert.Equal(5, urls.Count);
        Assert.Equal(urls.Order(StringComparer.Ordinal), Assert.Single(Details(current).Facts).Urls.Order(StringComparer.Ordinal));
        foreach (var result in new[] { previous, current })
        {
            var html = Encoding.UTF8.GetString(Assert.Single(result.Evidences).Content);
            var groups = html.Split("<h2>Articles grouped by adverse fact</h2>")[1].Split("</tbody>")[0];
            var sources = html.Split("<h2>Appearances of reviewed articles</h2>")[1].Split("</tbody>")[0];
            Assert.Equal(5, groups.Split("<tr><td>1</td>").Length - 1);
            Assert.Equal(7, sources.Split("<tr><td>1</td>").Length - 1);
            var articles = Details(result).Articles;
            Assert.Equal(5, articles.Count);
            var appearances = articles.SelectMany(article => article.Appearances).OrderBy(item => item.Position);
            Assert.Equal(Enumerable.Range(1, 7).Select(position => new NewsAppearance(1, 1, position)), appearances);
            Assert.Equal([1, 1, 1, 2, 2], articles.Select(article => article.Appearances.Count).Order());
        }
        var before = Assert.Single(previous.Findings);
        var after = Assert.Single(current.Findings);
        Assert.Equal(before.Severity, after.Severity);
        Assert.Equal(before.Url, after.Url);
        Assert.Empty(Compare(previous, current).Changes);
    }

    [Fact]
    public async Task t12_pagination_keeps_repeated_positions_without_spending_classification_slots()
    {
        var settings = WindowSettings("\"providers\":[\"bing\"],\"maxPages\":5,\"maxClassifications\":1,");
        var result = await RunAsync(new StubHandler(_ => Response(Story(1, Now))), settings,
            new ManualTimeProvider(Now), SyntheticCompany, TestTaxonomy);
        var payload = Details(result);
        Assert.Equal(2, Assert.Single(payload.Editions).Pages);
        Assert.Equal([new NewsAppearance(1, 1, 1), new NewsAppearance(1, 2, 1)], Assert.Single(payload.Articles).Appearances);
        Assert.Equal(1, payload.ArticlesClassified);
        Assert.False(payload.LimitReached);
        Assert.Single(result.Findings);
    }

    [Fact]
    public async Task t06_shortening_the_lookback_does_not_resolve_an_unchanged_three_year_old_story()
    {
        var story = Story(1, Now.AddYears(-3));
        var previous = await SearchBingAsync(story, 3650);
        var current = await SearchBingAsync(story, 365);

        Assert.Single(previous.Findings);
        Assert.Empty(current.Findings);
        Assert.False(current.IsPartial);
        Assert.False(Details(current).LimitReached);
        Assert.Equal(0, Compare(previous, current).ResolvedCount);
    }

    [Theory]
    [InlineData(60, 100, 100, 1, 0, 0)]
    [InlineData(100, 30, 100, 0, 1, 0)]
    [InlineData(100, 100, 20, 0, 0, 1)]
    public async Task t07_one_extra_story_does_not_resolve_the_displaced_story_at_each_cap(
        int articles, int classifications, int findings, int beyondArticles, int beyondClassifications, int beyondFindings)
    {
        var limit = Math.Min(articles, Math.Min(classifications, findings));
        var items = string.Concat(Enumerable.Range(1, limit).Select(i => Story(i, Now.AddHours(-i))));
        var previous = await SearchBingAsync(items, 365, articles, classifications, findings);
        var current = await SearchBingAsync(Story(0, Now) + items, 365, articles, classifications, findings);

        Assert.Equal(limit, previous.Findings.Count);
        Assert.False(Details(previous).LimitReached);
        Assert.Equal(limit, current.Findings.Count);
        var payload = Details(current);
        Assert.Equal(beyondArticles, payload.BeyondArticleLimit);
        Assert.Equal(beyondClassifications, payload.BeyondClassificationLimit);
        Assert.Equal(beyondFindings, payload.BeyondFindingLimit);
        Assert.False(current.IsPartial);
        var diff = Compare(previous, current);
        Assert.Equal(1, diff.NewCount);
        Assert.Equal(0, diff.ResolvedCount);
    }

    [Fact]
    public async Task t08_a_failed_google_window_preserves_the_missing_story_and_reports_the_new_one()
    {
        async Task<SourceScrapeResult> SearchAsync(bool outage)
        {
            var handler = new StubHandler(request =>
            {
                var uri = request.RequestUri!;
                if (uri.AbsolutePath != "/rss/search")
                {
                    return new HttpResponseMessage(HttpStatusCode.NotFound);
                }

                var query = Uri.UnescapeDataString(uri.Query);
                if (query.Contains("after:2026-01-02", StringComparison.Ordinal))
                {
                    return outage ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) : Response(Story(1, Now.AddMonths(-10)));
                }

                return Response(outage && query.Contains("after:2026-10-03", StringComparison.Ordinal)
                    ? Story(2, Now.AddDays(-1)) : string.Empty);
            });
            return await RunAsync(handler, WindowSettings("\"providers\":[\"google\"],"), new ManualTimeProvider(Now), SyntheticCompany, TestTaxonomy);
        }

        var previous = await SearchAsync(false);
        var current = await SearchAsync(true);
        Assert.Single(previous.Findings);
        Assert.False(previous.IsPartial);
        Assert.Single(current.Findings);
        Assert.True(current.IsPartial);
        var editions = Details(current).Editions;
        Assert.Equal(8, editions.Count);
        Assert.Equal(2, editions.Count(edition => edition.Error is not null));
        var diff = Compare(previous, current);
        Assert.Equal(1, diff.NewCount);
        Assert.Equal(0, diff.ResolvedCount);
    }

    [Fact]
    public async Task t12_acquittal_is_visible_for_review_without_erasing_or_adding_a_finding()
    {
        var original = Story(1, Now.AddDays(-2));
        var correction = Story(2, Now)
            .Replace("caso 2", "caso 1", StringComparison.Ordinal)
            .Replace("fue condenada", "fue absuelta", StringComparison.Ordinal);
        var result = await SearchBingAsync(original + correction, 365);
        Assert.Equal(2, Details(result).Articles.Count);
        var finding = Assert.Single(result.Findings);
        Assert.Equal(Severities.High, finding.Severity);
        Assert.EndsWith("/1", finding.Url, StringComparison.Ordinal);
        var payload = Details(result);
        Assert.True(payload.RequiresContextReview);
        var update = Assert.Single(payload.Articles, article => article.ContextReviewReason == "Acquittal");
        Assert.False(update.IsFinding);
        Assert.Null(update.ClassificationKey);
        Assert.Contains("absolución", update.Classification!.Summary, StringComparison.Ordinal);
        Assert.Empty(Compare(await SearchBingAsync(original, 365), result).Changes);
    }

    [Fact]
    public async Task t13_same_title_keeps_both_companies_and_attributes_only_the_target_in_either_order()
    {
        static string Item(int id, string name) =>
            $"<item><title>Proceso por narcotráfico</title><description>{name} fue condenada por narcotráfico</description><link>https://example.test/{id}</link><pubDate>{Now.AddHours(-id):R}</pubDate></item>";
        var target = Item(1, SyntheticCompany);
        var other = Item(2, "Otraempresa");
        var first = await SearchBingAsync(target + other, 365);
        var reversed = await SearchBingAsync(other + target, 365);
        foreach (var result in new[] { first, reversed })
        {
            var payload = Details(result);
            Assert.Equal(2, payload.Articles.Count);
            Assert.Equal("https://example.test/1", Assert.Single(result.Findings).Url);
            Assert.Equal("https://example.test/1", Assert.Single(Assert.Single(payload.Facts).Urls));
            Assert.False(Assert.Single(payload.Articles, article => article.Url.EndsWith("/2", StringComparison.Ordinal)).IsFinding);
        }
    }

    [Theory]
    [InlineData("denuncia", Involvements.Mentioned, null)]
    [InlineData("fue denunciada por", Involvements.Accused, Severities.High)]
    [InlineData("es víctima de", Involvements.Victim, null)]
    [InlineData("es investigada por", Involvements.Investigated, Severities.High)]
    [InlineData("es acusada de", Involvements.Accused, Severities.High)]
    [InlineData("fue condenada por", Involvements.Sentenced, Severities.High)]
    [InlineData("fue absuelta de", Involvements.Mentioned, null)]
    public async Task t14_role_and_severity_for_the_same_risk_term(string verb, string involvement, string? severity)
    {
        var story = Story(1, Now).Replace("fue condenada por", verb, StringComparison.Ordinal);
        var result = await SearchBingAsync(story, 365);
        var article = Assert.Single(Details(result).Articles);
        Assert.Equal(involvement, article.Classification!.Involvement);
        Assert.Equal(severity is not null, article.IsFinding);
        if (severity is null)
        {
            Assert.Empty(result.Findings);
        }
        else
        {
            Assert.Equal(severity, Assert.Single(result.Findings).Severity);
        }
    }

    [Theory]
    [InlineData("denunció", "Complainant")]
    [InlineData("presentó una denuncia por", "Complainant")]
    [InlineData("fue absuelto de", "Acquittal")]
    [InlineData("no fue absuelta de", "ConflictingOrNegated")]
    [InlineData("no fue condenada por", "ConflictingOrNegated")]
    [InlineData("participa en charla sobre", "MentionOnly")]
    public async Task t14_uncertain_context_requests_review_without_assigning_criminal_conduct(string verb, string reason)
    {
        var story = Story(1, Now).Replace("fue condenada por", verb, StringComparison.Ordinal);
        var result = await SearchBingAsync(story, 365);
        var article = Assert.Single(Details(result).Articles);
        Assert.Equal(reason, article.ContextReviewReason);
        Assert.True(result.Payload.GetProperty("requiresContextReview").GetBoolean());
        Assert.False(article.Classification!.IsAdverse);
        Assert.Empty(article.Classification.Categories);
        Assert.Empty(result.Findings);
        Assert.DoesNotContain("No adverse media", result.Summary, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("El tribunal absolvió a", "Acquittal")]
    [InlineData("El tribunal no absolvió a", "ConflictingOrNegated")]
    public async Task t14_subject_named_after_the_verb_requires_review(string prefix, string reason)
    {
        var item = Story(1, Now).Replace($"{SyntheticCompany} fue condenada por", $"{prefix} {SyntheticCompany} de", StringComparison.Ordinal);
        var result = await SearchBingAsync(item, 365);
        Assert.Empty(result.Findings);
        Assert.Equal(reason, Assert.Single(Details(result).Articles).ContextReviewReason);
    }

    [Fact]
    public async Task t14_conflicting_headline_and_excerpt_need_review_even_with_a_strong_keyword()
    {
        var item = Story(1, Now).Replace("</title>", $"</title><description>{SyntheticCompany} fue absuelta de narcotráfico</description>", StringComparison.Ordinal);
        var result = await SearchBingAsync(item, 365);
        Assert.Empty(result.Findings);
        Assert.Equal("ConflictingOrNegated", Assert.Single(Details(result).Articles).ContextReviewReason);
        Assert.Contains("señales de roles distintos", WebUtility.HtmlDecode(Encoding.UTF8.GetString(Assert.Single(result.Evidences).Content)), StringComparison.Ordinal);
    }

    [Fact]
    public async Task t14_acquittal_of_another_company_does_not_cancel_an_explicit_conviction()
    {
        var item = Story(1, Now).Replace("</title>", " y Otraempresa fue absuelta</title>", StringComparison.Ordinal);
        var result = await SearchBingAsync(item, 365);
        Assert.Equal(Severities.High, Assert.Single(result.Findings).Severity);
        Assert.False(Details(result).RequiresContextReview);
    }

    private static Task<SourceScrapeResult> SearchBingAsync(string items, int days, int articles = 60, int classifications = 30, int findings = 20)
    {
        var settings = WindowSettings($$"""
            "providers":["bing"],"maxPages":1,"lookbackDays":{{days}},
            "maxArticles":{{articles}},"maxClassifications":{{classifications}},"maxFindings":{{findings}},
            """);
        return RunAsync(new StubHandler(_ => Response(items)), settings, new ManualTimeProvider(Now), SyntheticCompany, TestTaxonomy);
    }

    private static string Story(int id, DateTimeOffset date) => $"""
        <item><title>{SyntheticCompany} fue condenada por narcotráfico en caso {id}</title>
        <link>https://example.test/story/{id}</link><pubDate>{date:R}</pubDate></item>
        """;

    private static HttpResponseMessage Response(string items) =>
        new(HttpStatusCode.OK) { Content = new StringContent(Feed(items), Encoding.UTF8, "application/xml") };

    private static AdverseMediaPayload Details(SourceScrapeResult result) =>
        result.Payload.Deserialize<AdverseMediaPayload>(PayloadOptions)!;

    private static FindingsDiffResult Compare(SourceScrapeResult previous, SourceScrapeResult current) =>
        FindingsDiff.Compare(Snapshot(previous), Snapshot(current));

    // Project the same fields as MonitoringRunFinalizer.LoadSnapshotsAsync without SQL.
    private static FindingsSnapshot Snapshot(SourceScrapeResult result)
    {
        var facts = result.Findings.Select(f => new FindingFact(
            "AM",
            FindingFingerprint.Compute("AM", f.FindingType, f.MatchedName, f.MatchedDocument, f.EventDate, f.Url, f.Description),
            f.FindingType, f.MatchedName, f.Severity)).ToList();
        var answered = new HashSet<string>(StringComparer.Ordinal) { "AM" };
        return new FindingsSnapshot(facts, answered, result.IsPartial ? answered : null);
    }
}
