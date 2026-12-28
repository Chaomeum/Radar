using System.Net;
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

public sealed class AdverseMediaReuseTests
{
    private const string BingRss = """
        <?xml version="1.0" encoding="UTF-8"?>
        <rss version="2.0" xmlns:News="https://www.bing.com/news/search"><channel>
        <item><title>Fiscalía acusa a Cosapi de corrupción</title>
        <link>http://www.bing.com/news/apiclick.aspx?url=https%3a%2f%2fwww.diariouno.pe%2fnota&amp;c=1</link>
        <description>Cosapi acusada de corrupción por la Fiscalía.</description><pubDate>Mon, 30 Nov 2026 02:03:00 GMT</pubDate><News:Source>Diario Uno</News:Source></item>
        </channel></rss>
        """;

    private static readonly RiskCategoryDescriptor Corruption = ClassificationRequests.Category(7, "CorruptionFraud", "Corruption", Severities.High, ("es", "corrupción"));

    private static readonly JsonSerializerOptions PayloadOptions = new(JsonSerializerOptions.Web) { Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } };

    [Fact]
    public async Task equal_scores_and_dates_select_the_same_articles_regardless_of_feed_order()
    {
        var items = Enumerable.Range(1, 31).Select(i => $"""
            <item><title>Cosapi denuncia corrupción en caso {i}</title>
            <link>https://example.org/{i}</link>
            <pubDate>Mon, 30 Nov 2026 02:03:00 GMT</pubDate></item>
            """).ToArray();

        static async Task<string[]> SelectedAsync(IEnumerable<string> entries)
        {
            var rss = $"<rss version='2.0'><channel>{string.Concat(entries)}</channel></rss>";
            var result = await RunAsync(new CountingRiskClassifier(), null, rss);
            var payload = Read(result);
            Assert.True(payload.LimitReached);
            Assert.Equal(1, payload.BeyondClassificationLimit);
            Assert.False(result.IsPartial);
            return [.. payload.Articles.Where(a => a.Classification is not null).Select(a => a.Title).Order(StringComparer.Ordinal)];
        }

        var forward = await SelectedAsync(items);
        Assert.Equal(30, forward.Length);
        Assert.Equal(forward, await SelectedAsync(items.Reverse()));
    }

    [Fact]
    public async Task a_live_search_stores_the_classification_key_and_the_next_search_reuses_the_classification()
    {
        var first = new CountingRiskClassifier();
        var live = await RunAsync(first, previous: null);
        var livePayload = Read(live);
        var classified = Assert.Single(livePayload.Articles, article => article.Classification is not null);

        Assert.Equal(1, first.Calls);
        Assert.True(live.HasMatches);
        Assert.Matches("^[0-9a-f]{64}$", classified.ClassificationKey);

        var second = new CountingRiskClassifier();
        var reused = await RunAsync(second, new PreviousResultDescriptor
        {
            RetrievedAt = livePayload.RetrievedAt,
            PayloadSchemaVersion = live.PayloadSchemaVersion,
            Payload = live.Payload,
            Mode = ReuseMode.On,
        });

        Assert.Equal(0, second.Calls);
        Assert.Equal(classified.ClassificationKey, Assert.Single(Read(reused).Articles, article => article.Classification is not null).ClassificationKey);
        Assert.Equal(
            live.Findings.Select(finding => (finding.RiskCategory, finding.Severity, finding.Involvement, finding.Url)),
            reused.Findings.Select(finding => (finding.RiskCategory, finding.Severity, finding.Involvement, finding.Url)));
    }

    private const string Syndicated = """
        <?xml version="1.0" encoding="UTF-8"?>
        <rss version="2.0" xmlns:News="https://www.bing.com/news/search"><channel>
        <item><title>Fiscalía acusa a Cosapi de corrupción y soborno</title>
        <link>http://www.bing.com/news/apiclick.aspx?url=https%3a%2f%2fwww.diariouno.pe%2fnota&amp;c=1</link>
        <description>Cosapi acusada de corrupción y soborno por la Fiscalía.</description><pubDate>Mon, 30 Nov 2026 02:03:00 GMT</pubDate><News:Source>Diario Uno</News:Source></item>
        <item><title>Fiscalía acusa a Cosapi de corrupción y soborno</title>
        <link>http://www.bing.com/news/apiclick.aspx?url=https%3a%2f%2fwww.otrodiario.pe%2fcopia&amp;c=2</link>
        <description>Cosapi acusada de corrupción y soborno por la Fiscalía.</description><pubDate>Tue, 01 Dec 2026 10:00:00 GMT</pubDate><News:Source>Otro Diario</News:Source></item>
        </channel></rss>
        """;

    private static readonly RiskCategoryDescriptor Bribery = ClassificationRequests.Category(8, "Bribery", "Bribery", Severities.High, ("es", "soborno"));

    [Fact]
    public async Task syndicated_copies_with_two_categories_are_one_fact_that_keeps_every_url()
    {
        var result = await RunAsync(new TaxonomyRiskClassifier(), previous: null, Syndicated, [Corruption, Bribery]);
        var payload = Read(result);

        Assert.Equal(1, result.MatchCount);
        Assert.Equal(1, payload.AdverseCount);
        Assert.Equal(1, payload.ConductCount);
        Assert.Equal(2, result.Findings.Count);
        Assert.Equal(["Bribery", "CorruptionFraud"], result.Findings.Select(finding => finding.RiskCategory).Order(StringComparer.Ordinal));
        Assert.Equal(2, Assert.Single(payload.Facts).Urls.Count);
    }

    private const string MinisterOnly = """
        <?xml version="1.0" encoding="UTF-8"?>
        <rss version="2.0" xmlns:News="https://www.bing.com/news/search"><channel>
        <item><title>Cosapi se reúne con el ministro de Transportes</title>
        <link>http://www.bing.com/news/apiclick.aspx?url=https%3a%2f%2fwww.diariouno.pe%2freunion&amp;c=1</link>
        <description>Cosapi se reunió con el ministro.</description><pubDate>Mon, 30 Nov 2026 02:03:00 GMT</pubDate><News:Source>Diario Uno</News:Source></item>
        </channel></rss>
        """;

    private static readonly RiskCategoryDescriptor PepLink = ClassificationRequests.Category(5, "GovernmentPepLinks", "Government and PEP links", Severities.Low, ("es", "ministro"));

    [Fact]
    public async Task a_government_link_is_reported_but_not_counted_as_conduct()
    {
        var result = await RunAsync(new TaxonomyRiskClassifier(), previous: null, MinisterOnly, [PepLink]);
        var payload = Read(result);

        Assert.Equal(1, result.MatchCount);
        Assert.Equal(0, payload.ConductCount);
        Assert.Equal(1, payload.GovernmentLinkCount);
        Assert.Equal("GovernmentPepLinks", Assert.Single(result.Findings).RiskCategory);
    }

    private static AdverseMediaPayload Read(SourceScrapeResult result) =>
        JsonSerializer.Deserialize<AdverseMediaPayload>(result.Payload.GetRawText(), PayloadOptions)!;

    private static async Task<SourceScrapeResult> RunAsync(IRiskClassifier classifier, PreviousResultDescriptor? previous, string? rss = null, IReadOnlyList<RiskCategoryDescriptor>? taxonomy = null)
    {
        var body = rss ?? BingRss;
        var factory = new StubFactory(new StubHandler(request => request.RequestUri!.Host == "bing.test"
            ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/xml") }
            : new HttpResponseMessage(HttpStatusCode.NotFound)));
        var scraper = new AdverseMediaScraper(
            factory,
            new SafeWebFetcher(factory, NullLogger<SafeWebFetcher>.Instance),
            classifier,
            new GoogleNewsUrlResolver(NullLogger<GoogleNewsUrlResolver>.Instance),
            TimeProvider.System,
            NullLogger<AdverseMediaScraper>.Instance);

        using var settings = JsonDocument.Parse("""
            {"baseUrl":"https://bing.test","providers":["bing"],"fullText":false,"lookbackDays":36500,
             "editions":[{"country":"PE","market":"es-PE","language":"es"}]}
            """);
        return await scraper.SearchAsync(
            new SourceQuery
            {
                SearchId = Guid.NewGuid(),
                ResultId = Guid.NewGuid(),
                TenantCode = "t",
                RequestedAt = DateTimeOffset.UtcNow,
                Subject = new SubjectDescriptor { Id = Guid.NewGuid(), Type = SubjectType.Company, Name = "Cosapi", Country = "PE" },
                Source = new SourceDescriptor { Code = AdverseMediaScraper.Code, TimeoutSeconds = 60, MaxConcurrency = 1, PayloadSchemaVersion = 1, Settings = settings.RootElement.Clone() },
                Settings = SourceSettings.From(settings.RootElement.Clone()),
                RiskTaxonomy = taxonomy ?? [Corruption],
                Previous = previous,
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
