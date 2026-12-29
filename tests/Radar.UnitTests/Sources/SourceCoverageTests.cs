using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Radar.Api.Domain.Screening;
using Radar.Api.Monitoring;
using Radar.Api.Screening;
using Radar.Contracts;
using Radar.Sources;
using Radar.Sources.Peru;
using Radar.Sources.Sanctions;
using Radar.UnitTests.Support;

namespace Radar.UnitTests.Sources;

public sealed class SourceCoverageTests
{
    private const string Company = "Zetaficticia";
    private static readonly DateTimeOffset Now = new(2027, 1, 2, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(HttpStatusCode.ServiceUnavailable, "unavailable", SearchErrorCodes.SourceUnavailable)]
    [InlineData(HttpStatusCode.OK, "<html>maintenance</html>", SearchErrorCodes.ParseError)]
    [InlineData(HttpStatusCode.OK, """{"lstDetalleCabecera":[]}""", null)]
    public async Task t04_only_a_valid_empty_indecopi_response_is_clean(HttpStatusCode status, string body, string? expectedError)
    {
        using var handler = new FakeHttpHandler(request => request.RequestUri!.AbsolutePath switch
        {
            "/token" => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""{"access_token":"synthetic"}""") },
            "/detalleEmpresa" => new HttpResponseMessage(status) { Content = new StringContent(body) },
            _ => throw new InvalidOperationException("Unexpected request"),
        });
        var scraper = new IndecopiScraper(IndecopiScraper.ComplaintsCode, new FakeHttpClientFactory(handler), new ManualTimeProvider(Now));
        var query = Query(scraper.SourceCode, new
        {
            tokenUrl = "https://example.test/token",
            apiUrl = "https://example.test",
            password = "synthetic",
            clientSecret = "synthetic",
        });

        if (expectedError is null)
        {
            var result = await scraper.SearchAsync(query, CancellationToken.None);
            Assert.False(result.HasMatches);
            Assert.Empty(result.Findings);
            Assert.False(result.IsPartial);
        }
        else
        {
            var error = await Assert.ThrowsAsync<SourceException>(() => scraper.SearchAsync(query, CancellationToken.None));
            Assert.Equal(expectedError, error.ErrorCode);
        }

        Assert.Equal(2, handler.Calls);
    }

    // Characterization only. An explicit delisting should be distinguishable from an active designation.
    [Fact]
    public async Task t09_a_dated_delisting_currently_has_the_same_type_and_severity_as_an_active_designation()
    {
        const string page = """
            <table><tr><td>01/02/2020</td><td>Zetaficticia</td></tr></table>
            <table><tr><td>06/15/2026</td><td>Zetaficticia</td></tr></table>
            """;
        using var handler = new FakeHttpHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(page) });
        async Task<FindingMessage> ReadAsync(string code, int table)
        {
            var scraper = new HtmlTableListScraper(code, code, "https://example.test/lists", table,
                new FakeHttpClientFactory(handler), new ManualTimeProvider(Now), NullLogger.Instance);
            return Assert.Single((await scraper.SearchAsync(Query(code, new { }), CancellationToken.None)).Findings);
        }

        var active = await ReadAsync("FTO", 0);
        var removed = await ReadAsync("FTODELIST", 1);
        Assert.Equal(new DateOnly(2020, 1, 2), active.EventDate);
        Assert.Equal(new DateOnly(2026, 6, 15), removed.EventDate);
        Assert.Equal(FindingTypes.Sanction, active.FindingType);
        Assert.Equal(Severities.High, active.Severity);
        Assert.Equal(active.FindingType, removed.FindingType);
        Assert.Equal(active.Severity, removed.Severity);
        Assert.Equal(RiskLevel.High, RiskLevels.From([removed.Severity]));
    }

    [Fact]
    public void t09_absence_alone_currently_resolves_news_when_the_source_answered()
    {
        var answered = new HashSet<string>(StringComparer.Ordinal) { "AM" };
        var previous = new FindingsSnapshot([new FindingFact("AM", "story", FindingTypes.AdverseMedia, Company, Severities.High)], answered);
        Assert.Equal(1, FindingsDiff.Compare(previous, new FindingsSnapshot([], answered)).ResolvedCount);
        Assert.Equal(0, FindingsDiff.Compare(previous, new FindingsSnapshot([], answered, answered)).ResolvedCount);
    }

    private static SourceQuery Query(string code, object settings)
    {
        var json = JsonSerializer.SerializeToElement(settings);
        return new SourceQuery
        {
            SearchId = Guid.NewGuid(),
            ResultId = Guid.NewGuid(),
            RequestedAt = Now,
            TenantCode = "test",
            Subject = new SubjectDescriptor { Id = Guid.NewGuid(), Type = SubjectType.Company, Name = Company,
                Country = code == "INDECOPI" ? "PE" : "US", TaxId = code == "INDECOPI" ? "00000000" : null },
            Source = new SourceDescriptor { Code = code, TimeoutSeconds = 60, MaxConcurrency = 1, PayloadSchemaVersion = 1, Settings = json },
            Settings = SourceSettings.From(json),
        };
    }
}
