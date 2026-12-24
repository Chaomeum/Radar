using System.Net;
using System.Text;
using System.Text.Json;
using Radar.Contracts;
using Radar.Sources;
using Radar.Sources.Peru;

namespace Radar.UnitTests.Sources.Peru;

public sealed class OsceScraperTests
{
    [Theory]
    [InlineData("null")]
    [InlineData("""{"searchInfo":null,"contratosE01":null}""")]
    [InlineData("""{"searchInfo":null,"contratosE01":[]}""")]
    public async Task the_contracts_view_treats_null_sections_as_no_contracts(string body)
    {
        var result = await SearchAsync(OsceView.Contracts, body);

        Assert.False(result.HasMatches);
        Assert.Contains("No State contracts", result.Summary);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("""{"proveedorT01":null}""")]
    public async Task the_profile_view_treats_a_null_supplier_as_not_registered(string body)
    {
        var result = await SearchAsync(OsceView.Profile, body);

        Assert.False(result.HasMatches);
        Assert.Contains("not registered", result.Summary);
    }

    [Fact]
    public async Task the_profile_view_tolerates_null_statistics()
    {
        var result = await SearchAsync(OsceView.Profile, """{"proveedorT01":{"nomRzsProv":"COSAPI","esHabilitado":true,"esAptoContratar":true},"estadisticaT01":null}""");

        Assert.False(result.HasMatches);
        Assert.Contains("no sanctions", result.Summary);
    }

    private static async Task<SourceScrapeResult> SearchAsync(OsceView view, string body)
    {
        var factory = new StubFactory(new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") }));
        var scraper = new OsceScraper(view, factory, TimeProvider.System);
        using var settings = JsonDocument.Parse("""{"baseUrl":"https://osce.test"}""");
        return await scraper.SearchAsync(
            new SourceQuery
            {
                SearchId = Guid.NewGuid(),
                ResultId = Guid.NewGuid(),
                TenantCode = "t",
                RequestedAt = DateTimeOffset.UtcNow,
                Subject = new SubjectDescriptor { Id = Guid.NewGuid(), Type = SubjectType.Company, Name = "Cosapi", Country = "PE", TaxId = "20552714378" },
                Source = new SourceDescriptor { Code = view == OsceView.Profile ? OsceScraper.ProfileCode : OsceScraper.ContractsCode, TimeoutSeconds = 60, MaxConcurrency = 1, PayloadSchemaVersion = 1, Settings = settings.RootElement.Clone() },
                Settings = SourceSettings.From(settings.RootElement.Clone()),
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
