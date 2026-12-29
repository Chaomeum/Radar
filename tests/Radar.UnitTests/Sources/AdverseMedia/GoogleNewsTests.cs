using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Radar.Contracts;
using Radar.Sources;
using Radar.Sources.AdverseMedia;
using Radar.Sources.Classification;
using Radar.Sources.Web;
using Radar.UnitTests.Support;

namespace Radar.UnitTests.Sources.AdverseMedia;

public sealed partial class GoogleNewsTests
{
    private const string GoogleRss = """
        <?xml version="1.0" encoding="UTF-8"?>
        <rss version="2.0"><channel>
        <item><title>Fiscalía acusa a Cosapi de corrupción - Diario Uno</title><link>https://news.google.com/rss/articles/CBMiABC?oc=5</link>
        <pubDate>Mon, 30 Nov 2026 02:03:00 GMT</pubDate><description>&lt;a&gt;x&lt;/a&gt;</description><source url="https://diariouno.pe">Diario Uno</source></item>
        <item><title>Sin separador de medio</title><link>https://news.google.com/rss/articles/CBMiDEF?oc=5</link></item>
        </channel></rss>
        """;

    private const string BingRss = """
        <?xml version="1.0" encoding="UTF-8"?>
        <rss version="2.0" xmlns:News="https://www.bing.com/news/search"><channel>
        <item><title>Fiscalía acusa a Cosapi de corrupción</title>
        <link>http://www.bing.com/news/apiclick.aspx?url=https%3a%2f%2fwww.diariouno.pe%2fnota%3futm_source%3dx&amp;c=1</link>
        <description>Cosapi acusada de corrupción por la Fiscalía.</description><pubDate>Mon, 30 Nov 2026 02:03:00 GMT</pubDate><News:Source>Diario Uno</News:Source></item>
        </channel></rss>
        """;

    [Fact]
    public void the_google_title_is_split_into_headline_and_outlet()
    {
        var articles = GoogleNewsRssParser.Parse(GoogleRss);

        Assert.Equal(2, articles.Count);
        Assert.Equal("Fiscalía acusa a Cosapi de corrupción", articles[0].Title);
        Assert.Equal("Diario Uno", articles[0].Outlet);
        Assert.Equal("https://diariouno.pe", articles[0].OutletUrl);
        Assert.Null(articles[0].Description);
        Assert.Equal([NewsProviders.Google], articles[0].Providers);
        Assert.Equal("Sin separador de medio", articles[1].Title);
    }

    [Fact]
    public void the_google_search_url_carries_language_region_and_edition()
    {
        var peru = new NewsEdition { Country = "PE", Market = "es-PE", Language = "es" };
        var spain = new NewsEdition { Country = "ES", Market = "es-ES", Language = "es" };

        Assert.Equal(
            "https://news.google.com/rss/search?q=Cosapi%20site%3Agob.pe&hl=es-419&gl=PE&ceid=PE:es-419",
            peru.GoogleSearchUri(new Uri("https://news.google.com"), "Cosapi site:gob.pe").AbsoluteUri);
        Assert.Contains("hl=es-ES&gl=ES&ceid=ES:es-ES", spain.GoogleSearchUri(new Uri("https://news.google.com"), "x").AbsoluteUri, StringComparison.Ordinal);
    }

    [Fact]
    public void the_url_of_the_article_is_read_from_the_response_of_google()
    {
        const string response = ")]}'\n\n[[\"wrb.fr\",\"Fbv4je\",\"[\\\"garturlres\\\",\\\"https://www.gob.pe/nota?a=1\\\\u0026b=2\\\",1]\",null]]";

        Assert.Equal("https://www.gob.pe/nota?a=1&b=2", GoogleNewsUrlResolver.ParseResponse(response));
        Assert.Null(GoogleNewsUrlResolver.ParseResponse("[]"));
        Assert.Equal("CBMiABC", GoogleNewsUrlResolver.ArticleId("https://news.google.com/rss/articles/CBMiABC?oc=5"));
        Assert.Equal(("123", "sig"), GoogleNewsUrlResolver.ParseParameters("<c-wiz data-n-a-sg=\"sig\" data-n-a-ts=\"123\">"));
    }

    [Fact]
    public void only_canonical_url_matches_merge_across_providers()
    {
        var bing = new NewsArticle { Title = "Fiscalía acusa a Cosapi", Link = "https://www.diariouno.pe/nota?utm_source=x", ResolvedUrl = "https://www.diariouno.pe/nota?utm_source=x", Description = "Excerpt", Providers = [NewsProviders.Bing] };
        var google = new NewsArticle { Title = "Fiscalía  acusa a COSAPI", Link = "https://news.google.com/rss/articles/CBMi?oc=5", Providers = [NewsProviders.Google] };
        var sameUrl = new NewsArticle { Title = "Otro titular", Link = "g2", ResolvedUrl = "https://diariouno.pe/nota/", Providers = [NewsProviders.Google] };

        var merged = NewsDeduplicator.Merge([bing, google, sameUrl]);

        Assert.Equal(2, merged.Count);
        var article = Assert.Single(merged, item => item.Link == bing.Link);
        Assert.Equal(google.Link, merged[1].Link);
        Assert.Equal("Excerpt", article.Description);
        Assert.Equal([NewsProviders.Bing, NewsProviders.Google], article.Providers);
    }

    [Fact]
    public async Task provider_failures_are_partial_and_unresolved_links_remain_separate()
    {
        var failing = await SearchAsync(bingStatus: HttpStatusCode.InternalServerError, bingBody: string.Empty);
        Assert.Equal(2, failing.ArticlesFound);
        Assert.Contains(failing.Editions, edition => edition.Provider == NewsProviders.Bing && edition.Error is not null);
        Assert.Contains(failing.Editions, edition => edition.Provider == NewsProviders.Google && edition.Error is null);

        var both = await SearchAsync(bingStatus: HttpStatusCode.OK, bingBody: BingRss);
        var articles = both.Articles.Where(a => a.Title.StartsWith("Fiscalía", StringComparison.Ordinal)).ToArray();
        Assert.Equal(2, articles.Length);
        Assert.Equal([NewsProviders.Bing, NewsProviders.Google], articles.Select(a => Assert.Single(a.Providers)).Order());
        Assert.Equal(3, both.ArticlesFound);
    }

    [Fact]
    public async Task the_cap_of_articles_keeps_the_ones_that_mention_the_subject_over_the_most_recent()
    {
        var recent = string.Concat(Enumerable.Range(1, 5).Select(i =>
            $"<item><title>Noticia general {i}</title><link>https://news.google.com/rss/articles/R{i}?oc=5</link><pubDate>Mon, 30 Nov 2026 0{i}:00:00 GMT</pubDate></item>"));
        var old = "<item><title>Indecopi sanciona a Cosapi por corrupción</title><link>https://news.google.com/rss/articles/OLD?oc=5</link><pubDate>Mon, 17 Oct 2022 02:00:00 GMT</pubDate></item>";
        var feed = $"""<?xml version="1.0" encoding="UTF-8"?><rss version="2.0"><channel>{recent}{old}</channel></rss>""";

        var payload = await SearchAsync(HttpStatusCode.InternalServerError, string.Empty, feed, maxArticles: 3);

        Assert.Contains(payload.Articles, a => a.Title.StartsWith("Indecopi", StringComparison.Ordinal));
    }

    [Fact]
    public async Task a_search_where_google_fails_is_flagged_as_partial_instead_of_looking_complete()
    {
        var handler = new StubHandler(request => request.RequestUri!.Host == "bing.test"
            ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(BingRss, Encoding.UTF8, "application/xml") }
            : new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));

        var result = await RunAsync(handler, maxArticles: 60);
        var payload = JsonSerializer.Deserialize<AdverseMediaPayload>(result.Payload.GetRawText(), PayloadOptions)!;

        Assert.True(payload.IsPartial);
        Assert.True(result.IsPartial);
        Assert.All(
            payload.Editions.Where(edition => edition.Provider == NewsProviders.Google),
            edition => Assert.Equal(SearchErrorCodes.SourceUnavailable, edition.ErrorCode));
        Assert.All(payload.Editions.Where(edition => edition.Provider == NewsProviders.Bing), edition => Assert.Null(edition.ErrorCode));
        Assert.Contains("Partial result: 2 of 3 news queries failed (Google News)", result.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public async Task a_search_where_every_query_answers_is_not_partial()
    {
        var result = await RunAsync(
            new StubHandler(request => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(request.RequestUri!.Host == "bing.test" ? BingRss : GoogleRss, Encoding.UTF8, "application/xml"),
            }),
            maxArticles: 60);
        var payload = JsonSerializer.Deserialize<AdverseMediaPayload>(result.Payload.GetRawText(), PayloadOptions)!;

        Assert.False(payload.IsPartial);
        Assert.False(result.IsPartial);
        Assert.DoesNotContain("Partial", result.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public async Task when_every_provider_rate_limits_the_search_asks_for_the_longest_wait_they_gave()
    {
        var handler = new StubHandler(request =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
            response.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(request.RequestUri!.Host == "google.test" ? 45 : 20));
            return response;
        });

        var failure = await Assert.ThrowsAsync<SourceException>(() => RunAsync(handler, maxArticles: 60));

        Assert.Equal(SearchErrorCodes.RateLimited, failure.ErrorCode);
        Assert.True(failure.Retryable);
        Assert.Equal(TimeSpan.FromSeconds(45), failure.RetryAfter);
    }

    [Fact]
    public async Task by_default_google_is_asked_for_each_quarter_of_the_last_year_and_bing_without_dates()
    {
        var searches = new System.Collections.Concurrent.ConcurrentBag<Uri>();
        var handler = new StubHandler(request =>
        {
            searches.Add(request.RequestUri!);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Feed(string.Empty), Encoding.UTF8, "application/xml") };
        });

        var result = await RunAsync(handler, WindowSettings(string.Empty), new ManualTimeProvider(Now));
        var payload = JsonSerializer.Deserialize<AdverseMediaPayload>(result.Payload.GetRawText(), PayloadOptions)!;

        var google = searches.Where(uri => uri.Host == "google.test").Select(uri => Uri.UnescapeDataString(uri.Query)).ToList();
        Assert.Equal(8, google.Count);
        Assert.Contains(google, q => q.Contains("q=\"Cosapi\" after:2026-10-03 before:2027-01-03&", StringComparison.Ordinal));
        Assert.Contains(google, q => q.Contains("q=\"Cosapi\" site:gob.pe after:2026-01-02 ", StringComparison.Ordinal));
        Assert.All(searches.Where(uri => uri.Host == "bing.test"), uri => Assert.DoesNotContain("after:", Uri.UnescapeDataString(uri.Query), StringComparison.Ordinal));
        Assert.Equal(365, payload.Settings.LookbackDays);
        Assert.Equal(92, payload.Settings.GoogleWindowDays);
    }

    [Fact]
    public async Task the_cap_of_articles_keeps_news_from_every_window_instead_of_only_the_most_recent()
    {
        var recent = string.Concat(Enumerable.Range(1, 5).Select(i =>
            $"<item><title>Cosapi gana contrato {i}</title><link>https://news.google.com/rss/articles/R{i}?oc=5</link><pubDate>Mon, 21 Dec 2026 0{i}:00:00 GMT</pubDate></item>"));
        var old = "<item><title>Cosapi investigada por colusión</title><link>https://news.google.com/rss/articles/OLD?oc=5</link><pubDate>Sun, 15 Feb 2026 02:00:00 GMT</pubDate></item>";
        var handler = new StubHandler(request => request.RequestUri!.AbsolutePath == "/rss/search"
            ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Feed(recent + old), Encoding.UTF8, "application/xml") }
            : new HttpResponseMessage(HttpStatusCode.NotFound));

        var result = await RunAsync(handler, WindowSettings("\"providers\":[\"google\"],\"maxArticles\":3,"), new ManualTimeProvider(Now));
        var payload = JsonSerializer.Deserialize<AdverseMediaPayload>(result.Payload.GetRawText(), PayloadOptions)!;

        Assert.Equal(3, payload.Articles.Count);
        Assert.Contains(payload.Articles, article => article.Title.Contains("colusión", StringComparison.Ordinal));
    }

    private static readonly DateTimeOffset Now = new(2027, 1, 2, 12, 0, 0, TimeSpan.Zero);

    private static string Feed(string items) => $"""<?xml version="1.0" encoding="UTF-8"?><rss version="2.0"><channel>{items}</channel></rss>""";

    private static string WindowSettings(string extra) =>
        $$"""{{{extra}}"baseUrl":"https://bing.test","googleBaseUrl":"https://google.test","fullText":false,"editions":[{"country":"PE","market":"es-PE","language":"es"}]}""";

    private static readonly JsonSerializerOptions PayloadOptions = new(JsonSerializerOptions.Web) { Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } };

    private static async Task<AdverseMediaPayload> SearchAsync(HttpStatusCode bingStatus, string bingBody, string? googleBody = null, int maxArticles = 60)
    {
        var handler = new StubHandler(request => request.RequestUri!.Host switch
        {
            "bing.test" => new HttpResponseMessage(bingStatus) { Content = new StringContent(bingBody, Encoding.UTF8, "application/xml") },
            "google.test" when request.RequestUri.AbsolutePath == "/rss/search" => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(googleBody ?? GoogleRss, Encoding.UTF8, "application/xml") },
            _ => new HttpResponseMessage(HttpStatusCode.NotFound),
        });
        var result = await RunAsync(handler, maxArticles);
        return JsonSerializer.Deserialize<AdverseMediaPayload>(result.Payload.GetRawText(), PayloadOptions)!;
    }

    private static Task<SourceScrapeResult> RunAsync(StubHandler handler, int maxArticles) =>
        RunAsync(
            handler,
            $$"""
            {"baseUrl":"https://bing.test","googleBaseUrl":"https://google.test","fullText":false,"lookbackDays":36500,"googleWindowDays":0,"maxArticles":{{maxArticles}},
             "editions":[{"country":"PE","market":"es-PE","language":"es"}]}
            """,
            TimeProvider.System);

    private static async Task<SourceScrapeResult> RunAsync(
        StubHandler handler,
        string settingsJson,
        TimeProvider timeProvider,
        string subjectName = "Cosapi",
        IReadOnlyList<RiskCategoryDescriptor>? taxonomy = null)
    {
        var factory = new StubFactory(handler);
        var scraper = new AdverseMediaScraper(
            factory,
            new SafeWebFetcher(factory, NullLogger<SafeWebFetcher>.Instance),
            new TaxonomyRiskClassifier(),
            new GoogleNewsUrlResolver(NullLogger<GoogleNewsUrlResolver>.Instance),
            timeProvider,
            NullLogger<AdverseMediaScraper>.Instance);

        using var settings = JsonDocument.Parse(settingsJson);
        return await scraper.SearchAsync(
            new SourceQuery
            {
                SearchId = Guid.NewGuid(),
                ResultId = Guid.NewGuid(),
                TenantCode = "t",
                RequestedAt = timeProvider.GetUtcNow(),
                Subject = new SubjectDescriptor { Id = Guid.NewGuid(), Type = SubjectType.Company, Name = subjectName, Country = "PE" },
                Source = new SourceDescriptor { Code = "AM", TimeoutSeconds = 60, MaxConcurrency = 1, PayloadSchemaVersion = 1, Settings = settings.RootElement.Clone() },
                Settings = SourceSettings.From(settings.RootElement.Clone()),
                RiskTaxonomy = taxonomy ?? SeedTaxonomy.Categories,
            },
            CancellationToken.None);
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(respond(request));
    }

    private sealed class StubFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }
}
