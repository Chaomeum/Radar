using System.Net;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Radar.Contracts;
using Radar.Sources;
using Radar.Sources.AdverseMedia;
using Radar.UnitTests.Support;

namespace Radar.UnitTests.Sources.AdverseMedia;

public sealed class NewsThrottlingTests
{
    [Fact]
    public async Task after_repeated_503_from_google_its_requests_are_paused_without_reaching_it()
    {
        var clock = new ManualTimeProvider(DateTimeOffset.Parse("2026-12-08T06:00:00Z", System.Globalization.CultureInfo.InvariantCulture));
        var google = 0;
        var other = 0;
        using var gate = Gate(new NewsThrottlingOptions { Enabled = true, GoogleHost = "google.test", GoogleRequestsPerMinute = 0, BreakAfter = 3, BreakSeconds = 60 }, clock);
        using var client = Client(
            gate,
            request =>
            {
                if (request.RequestUri!.Host == "google.test")
                {
                    google++;
                    return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
                }

                other++;
                return new HttpResponseMessage(HttpStatusCode.OK);
            });

        for (var i = 0; i < 3; i++)
        {
            using var response = await client.GetAsync(new Uri("https://google.test/rss/search"));
            Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        }

        var paused = await Assert.ThrowsAsync<SourceException>(() => client.GetAsync(new Uri("https://google.test/rss/search")));
        Assert.Equal(SearchErrorCodes.RateLimited, paused.ErrorCode);
        Assert.True(paused.Retryable);
        Assert.Equal(TimeSpan.FromSeconds(60), paused.RetryAfter);
        Assert.Equal(3, google);

        using (var unrelated = await client.GetAsync(new Uri("https://other.test/")))
        {
            Assert.Equal(1, other);
        }

        clock.Advance(TimeSpan.FromSeconds(61));
        using var retried = await client.GetAsync(new Uri("https://google.test/rss/search"));
        Assert.Equal(4, google);
    }

    [Fact]
    public async Task a_success_between_failures_keeps_the_circuit_closed()
    {
        var statuses = new Queue<HttpStatusCode>([HttpStatusCode.TooManyRequests, HttpStatusCode.TooManyRequests, HttpStatusCode.OK, HttpStatusCode.TooManyRequests, HttpStatusCode.OK]);
        using var gate = Gate(new NewsThrottlingOptions { Enabled = true, GoogleHost = "google.test", GoogleRequestsPerMinute = 0, BreakAfter = 3 }, TimeProvider.System);
        using var client = Client(
            gate,
            _ => new HttpResponseMessage(statuses.Dequeue()));

        for (var i = 0; i < 5; i++)
        {
            using var response = await client.GetAsync(new Uri("https://google.test/rss/search"));
        }

        Assert.Empty(statuses);
    }

    [Fact]
    public async Task a_request_that_gets_no_turn_in_time_fails_as_rate_limited_without_reaching_the_provider()
    {
        var calls = 0;
        using var gate = Gate(new NewsThrottlingOptions { Enabled = true, GoogleHost = "google.test", GoogleRequestsPerMinute = 12, MaxWaitSeconds = 0.05 }, TimeProvider.System);
        using var client = Client(
            gate,
            _ =>
            {
                calls++;
                return new HttpResponseMessage(HttpStatusCode.OK);
            });

        using (var first = await client.GetAsync(new Uri("https://google.test/rss/search")))
        {
            Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        }

        var paced = await Assert.ThrowsAsync<SourceException>(() => client.GetAsync(new Uri("https://google.test/rss/search")));
        Assert.Equal(SearchErrorCodes.RateLimited, paced.ErrorCode);
        Assert.Equal(1, calls);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void the_throttle_is_in_the_pipeline_of_the_sources_client_only_when_enabled(bool enabled)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Radar:Sources:NewsThrottling:Enabled"] = enabled.ToString() })
            .Build();
        var services = new ServiceCollection().AddLogging();
        services.AddRadarSources(configuration);
        using var provider = services.BuildServiceProvider();

        var builder = new RecordingBuilder(provider);
        foreach (var action in provider.GetRequiredService<IOptionsMonitor<HttpClientFactoryOptions>>().Get(SourceHttp.ClientName).HttpMessageHandlerBuilderActions)
        {
            action(builder);
        }

        Assert.Equal(enabled, builder.AdditionalHandlers.OfType<NewsThrottlingHandler>().Any());
    }

    private static NewsProviderGate Gate(NewsThrottlingOptions options, TimeProvider clock) =>
        new(Options.Create(options), clock, NullLogger<NewsProviderGate>.Instance);

    private static HttpClient Client(NewsProviderGate gate, Func<HttpRequestMessage, HttpResponseMessage> respond) =>
        new(new NewsThrottlingHandler(gate) { InnerHandler = new StubHandler(respond) });

    private sealed class RecordingBuilder(IServiceProvider services) : HttpMessageHandlerBuilder
    {
        public override string? Name { get; set; } = SourceHttp.ClientName;
        public override HttpMessageHandler PrimaryHandler { get; set; } = new HttpClientHandler();
        public override IList<DelegatingHandler> AdditionalHandlers { get; } = [];
        public override IServiceProvider Services => services;

        public override HttpMessageHandler Build() => PrimaryHandler;
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(respond(request));
    }
}
