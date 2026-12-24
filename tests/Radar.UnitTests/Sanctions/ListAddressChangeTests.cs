using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Radar.Contracts;
using Radar.Sources;
using Radar.Sources.Sanctions;
using Radar.UnitTests.Support;

namespace Radar.UnitTests.Sanctions;

public sealed class ListAddressChangeTests
{
    private const string OldAddress = "https://lists.test/old.json";
    private const string NewAddress = "https://lists.test/new.json";

    [Fact]
    public async Task a_changed_list_address_is_fetched_on_the_next_search_before_the_cache_expires()
    {
        var requested = new List<string>();
        var clock = new ManualTimeProvider(new DateTimeOffset(2026, 12, 14, 9, 0, 0, TimeSpan.Zero));
        using var scraper = new WorldBankDebarredScraper(new StubFactory(requested), clock, NullLogger<WorldBankDebarredScraper>.Instance);

        await SearchAsync(scraper, "ACME CONSTRUCTION", OldAddress);
        clock.Advance(TimeSpan.FromMinutes(10));
        await SearchAsync(scraper, "ACME CONSTRUCTION", OldAddress);
        var afterTheChange = await SearchAsync(scraper, "ACME CONSTRUCTION", NewAddress);

        Assert.Equal([OldAddress, NewAddress], requested);
        Assert.True(afterTheChange.HasMatches);
    }

    [Fact]
    public async Task the_scoring_settings_do_not_reload_the_list()
    {
        var requested = new List<string>();
        var clock = new ManualTimeProvider(new DateTimeOffset(2026, 12, 14, 9, 0, 0, TimeSpan.Zero));
        using var scraper = new WorldBankDebarredScraper(new StubFactory(requested), clock, NullLogger<WorldBankDebarredScraper>.Instance);

        await SearchAsync(scraper, "ACME CONSTRUCTION", OldAddress, minScore: 85);
        await SearchAsync(scraper, "ACME CONSTRUCTION", OldAddress, minScore: 90);

        Assert.Equal([OldAddress], requested);
    }

    private static Task<SourceScrapeResult> SearchAsync(WorldBankDebarredScraper scraper, string name, string listUrl, int minScore = 85)
    {
        using var settings = JsonDocument.Parse($$"""{"listUrl":"{{listUrl}}","apiKey":"public","minScore":{{minScore}}}""");
        var root = settings.RootElement.Clone();
        return scraper.SearchAsync(
            new SourceQuery
            {
                SearchId = Guid.NewGuid(),
                ResultId = Guid.NewGuid(),
                TenantCode = "t",
                RequestedAt = DateTimeOffset.UtcNow,
                Subject = new SubjectDescriptor { Id = Guid.NewGuid(), Type = SubjectType.Company, Name = name },
                Source = new SourceDescriptor { Code = WorldBankDebarredScraper.Code, TimeoutSeconds = 60, MaxConcurrency = 1, PayloadSchemaVersion = 1, Settings = root },
                Settings = SourceSettings.From(root),
            },
            CancellationToken.None);
    }

    private sealed class StubFactory(List<string> requested) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(new StubHandler(requested), disposeHandler: true);
    }

    private sealed class StubHandler(List<string> requested) : HttpMessageHandler
    {
        private const string Body = """
            {"response":{"ZPROCSUPP":[{"SUPP_ID":"1","SUPP_NAME":"ACME CONSTRUCTION","SUPP_TYPE_CODE":"F","COUNTRY_NAME":"Peru","DEBAR_FROM_DATE":"2014-05-28","SUPP_ELIG_STAT":"DEBARRED"}]}}
            """;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            requested.Add(request.RequestUri!.ToString());
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Body, Encoding.UTF8, "application/json") });
        }
    }
}
