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

public sealed class GoogleLinkReuseTests
{
    private const string Link = "https://news.google.com/rss/articles/CBMiABC?oc=5";
    private const string StoredUrl = "https://diariouno.pe/stored";
    private const string LiveUrl = "https://diariouno.pe/live";

    private static readonly JsonSerializerOptions PayloadOptions = new(JsonSerializerOptions.Web) { Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } };

    [Fact]
    public async Task with_mode_on_the_same_google_link_reuses_the_stored_address_without_calling_google()
    {
        var run = new GoogleRun();

        var (payload, query) = await run.SearchAsync(Previous(ReuseMode.On, (Link, StoredUrl)));

        Assert.Equal(0, run.ResolverCalls);
        Assert.Equal(StoredUrl, Assert.Single(payload.Articles).ResolvedUrl);
        Assert.Equal(1, query.Reuse.Count(ReuseMetrics.Resolution, ReuseMetrics.Reused));
    }

    [Fact]
    public async Task a_different_google_link_is_resolved_live()
    {
        var run = new GoogleRun();

        var (payload, query) = await run.SearchAsync(Previous(ReuseMode.On, ("https://news.google.com/rss/articles/OTHER?oc=5", StoredUrl)));

        Assert.Equal(2, run.ResolverCalls);
        Assert.Equal(LiveUrl, Assert.Single(payload.Articles).ResolvedUrl);
        Assert.Equal(1, query.Reuse.Count(ReuseMetrics.Resolution, ReuseMetrics.Live));
    }

    [Fact]
    public async Task a_previous_resolution_that_failed_is_not_reused()
    {
        var run = new GoogleRun();

        var (payload, query) = await run.SearchAsync(Previous(ReuseMode.On, (Link, null)));

        Assert.Equal(2, run.ResolverCalls);
        Assert.Equal(LiveUrl, Assert.Single(payload.Articles).ResolvedUrl);
        Assert.Equal(1, query.Reuse.Count(ReuseMetrics.Resolution, ReuseMetrics.Live));
    }

    [Fact]
    public async Task with_mode_shadow_google_is_called_the_live_address_is_served_and_a_difference_counts_as_a_mismatch()
    {
        var source = "AM-" + Guid.NewGuid().ToString("N");
        using var recorder = new ReuseItemsRecorder(source);
        var run = new GoogleRun();

        var (payload, query) = await run.SearchAsync(Previous(ReuseMode.Shadow, (Link, StoredUrl)), source);

        Assert.Equal(2, run.ResolverCalls);
        Assert.Equal(LiveUrl, Assert.Single(payload.Articles).ResolvedUrl);
        Assert.Equal(1, query.Reuse.Count(ReuseMetrics.Resolution, ReuseMetrics.Mismatch));
        Assert.Contains((ReuseMetrics.Resolution, ReuseMetrics.Mismatch), recorder.Items);
    }

    [Fact]
    public async Task without_a_previous_result_every_google_link_is_resolved_live_and_nothing_is_counted()
    {
        var run = new GoogleRun();

        var (payload, query) = await run.SearchAsync(previous: null);

        Assert.Equal(2, run.ResolverCalls);
        Assert.Equal(LiveUrl, Assert.Single(payload.Articles).ResolvedUrl);
        Assert.Equal(0, query.Reuse.Count(ReuseMetrics.Resolution, ReuseMetrics.Live));
    }

    private static PreviousResultDescriptor Previous(ReuseMode mode, (string Url, string? ResolvedUrl) article) => new()
    {
        RetrievedAt = DateTimeOffset.UtcNow.AddDays(-30),
        PayloadSchemaVersion = AdverseMediaPayload.SchemaVersion,
        Payload = JsonSerializer.SerializeToElement(new { articles = new[] { new { url = article.Url, resolvedUrl = article.ResolvedUrl } } }),
        Mode = mode,
    };

    /// <summary>One AM search against Google News only, with one note whose link the resolver turns into <see cref="LiveUrl"/>.</summary>
    private sealed class GoogleRun
    {
        private const string Rss = $"""
            <?xml version="1.0" encoding="UTF-8"?>
            <rss version="2.0"><channel>
            <item><title>Fiscalía acusa a Cosapi de corrupción - Diario Uno</title><link>{Link}</link>
            <pubDate>Mon, 30 Nov 2026 02:03:00 GMT</pubDate><source url="https://diariouno.pe">Diario Uno</source></item>
            </channel></rss>
            """;

        private const string Resolved = ")]}'\n\n[[\"wrb.fr\",\"Fbv4je\",\"[\\\"garturlres\\\",\\\"" + LiveUrl + "\\\",1]\",null]]";

        private int _resolverCalls;

        public int ResolverCalls => _resolverCalls;

        public async Task<(AdverseMediaPayload Payload, SourceQuery Query)> SearchAsync(PreviousResultDescriptor? previous, string source = AdverseMediaScraper.Code)
        {
            var factory = new StubFactory(new StubHandler(Respond));
            var scraper = new AdverseMediaScraper(
                factory,
                new SafeWebFetcher(factory, NullLogger<SafeWebFetcher>.Instance),
                new TaxonomyRiskClassifier(),
                new GoogleNewsUrlResolver(NullLogger<GoogleNewsUrlResolver>.Instance),
                TimeProvider.System,
                NullLogger<AdverseMediaScraper>.Instance);

            using var settings = JsonDocument.Parse("""
                {"googleBaseUrl":"https://google.test","providers":["google"],"fullText":false,"lookbackDays":36500,
                 "editions":[{"country":"ES","market":"es-ES","language":"es"}]}
                """);
            var query = new SourceQuery
            {
                SearchId = Guid.NewGuid(),
                ResultId = Guid.NewGuid(),
                TenantCode = "t",
                RequestedAt = DateTimeOffset.UtcNow,
                Subject = new SubjectDescriptor { Id = Guid.NewGuid(), Type = SubjectType.Company, Name = "Cosapi", Country = "ES" },
                Source = new SourceDescriptor { Code = source, TimeoutSeconds = 60, MaxConcurrency = 1, PayloadSchemaVersion = 1, Settings = settings.RootElement.Clone() },
                Settings = SourceSettings.From(settings.RootElement.Clone()),
                RiskTaxonomy = SeedTaxonomy.Categories,
                Previous = previous,
            };
            var result = await scraper.SearchAsync(query, CancellationToken.None);
            return (JsonSerializer.Deserialize<AdverseMediaPayload>(result.Payload.GetRawText(), PayloadOptions)!, query);
        }

        private HttpResponseMessage Respond(HttpRequestMessage request)
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path == "/rss/search")
            {
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Rss, Encoding.UTF8, "application/xml") };
            }

            Interlocked.Increment(ref _resolverCalls);
            return path.StartsWith("/rss/articles/", StringComparison.Ordinal)
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<c-wiz data-n-a-sg=\"sig\" data-n-a-ts=\"123\">", Encoding.UTF8, "text/html") }
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Resolved, Encoding.UTF8, "application/json") };
        }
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
