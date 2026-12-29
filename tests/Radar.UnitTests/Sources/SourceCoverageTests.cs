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
    [Theory]
    [InlineData("01/02/2020", 2020)]
    [InlineData("01/02/2027", 2027)]
    public async Task t09_a_dated_delisting_currently_has_the_same_type_and_severity_as_an_active_designation(string listed, int year)
    {
        var page = $"""
            <table><tr><td>{listed}</td><td>Zetaficticia</td></tr></table>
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
        Assert.Equal(new DateOnly(year, 1, 2), active.EventDate);
        Assert.Equal(new DateOnly(2026, 6, 15), removed.EventDate);
        Assert.Equal(FindingTypes.Sanction, active.FindingType);
        Assert.Equal(Severities.High, active.Severity);
        Assert.Equal(active.FindingType, removed.FindingType);
        Assert.Equal(active.Severity, removed.Severity);
        Assert.Equal(RiskLevel.High, RiskLevels.From([removed.Severity]));
        Assert.Equal(RiskLevel.High, RiskLevels.From([active.Severity, removed.Severity]));
        Assert.Equal(RiskLevel.High, RiskLevels.From([removed.Severity, Severities.High]));
    }

    [Fact]
    public void t09_absence_alone_currently_resolves_news_when_the_source_answered()
    {
        var answered = new HashSet<string>(StringComparer.Ordinal) { "AM" };
        var previous = new FindingsSnapshot([new FindingFact("AM", "story", FindingTypes.AdverseMedia, Company, Severities.High)], answered);
        Assert.Equal(1, FindingsDiff.Compare(previous, new FindingsSnapshot([], answered)).ResolvedCount);
        Assert.Equal(0, FindingsDiff.Compare(previous, new FindingsSnapshot([], answered, answered)).ResolvedCount);
    }

    [Fact]
    public async Task t11_world_bank_matches_the_company_name_without_verifying_the_input_ruc()
    {
        const string json = """{"response":{"ZPROCSUPP":[{"SUPP_ID":"demo","SUPP_NAME":"Zetaficticia","SUPP_TYPE_CODE":"F"}]}}""";
        using var handler = new FakeHttpHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json) });
        using var scraper = new WorldBankDebarredScraper(new FakeHttpClientFactory(handler), new ManualTimeProvider(Now),
            NullLogger<WorldBankDebarredScraper>.Instance);
        var query = Query(scraper.SourceCode, new { apiKey = "synthetic", listUrl = "https://example.test/list" });
        var company = query.Subject with { Country = "PE", TaxId = "20000000001" };
        var result = await scraper.SearchAsync(query with { Subject = company }, CancellationToken.None);
        var finding = Assert.Single(result.Findings);
        Assert.Null(finding.MatchedDocument);
        Assert.Equal(Severities.High, finding.Severity);
        Assert.DoesNotContain(company.TaxId, handler.LastUri!.AbsoluteUri, StringComparison.Ordinal);
        var person = await scraper.SearchAsync(query with { Subject = company with { Type = SubjectType.Person, TaxId = null } }, CancellationToken.None);
        Assert.Empty(person.Findings);
    }

    [Fact]
    public async Task t15_un_alias_preserves_reference_and_excludes_the_wrong_subject_type()
    {
        const string xml = """
            <CONSOLIDATED_LIST><ENTITIES><ENTITY>
            <DATAID>101</DATAID><FIRST_NAME>Grupo Inventado</FIRST_NAME><REFERENCE_NUMBER>TEST.001</REFERENCE_NUMBER>
            <LISTED_ON>2026-04-15</LISTED_ON><ENTITY_ALIAS><ALIAS_NAME>Zetaficticia</ALIAS_NAME></ENTITY_ALIAS>
            </ENTITY></ENTITIES></CONSOLIDATED_LIST>
            """;
        using var handler = new FakeHttpHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(xml) });
        using var scraper = new UnScraper(new FakeHttpClientFactory(handler), new ManualTimeProvider(Now), NullLogger<UnScraper>.Instance);
        var query = Query(scraper.SourceCode, new { listUrl = "https://example.test/list" });
        var result = await scraper.SearchAsync(query, CancellationToken.None);
        Assert.Equal(new DateOnly(2026, 4, 15), Assert.Single(result.Findings).EventDate);
        Assert.Equal("TEST.001", result.Payload.GetProperty("matches")[0].GetProperty("referenceNumber").GetString());
        var person = await scraper.SearchAsync(query with { Subject = query.Subject with { Type = SubjectType.Person } }, CancellationToken.None);
        Assert.Empty(person.Findings);
    }

    [Theory]
    [InlineData("AA", Severities.High)]
    [InlineData("BB", Severities.Medium)]
    [InlineData("CC", null)]
    [InlineData(null, null)]
    public async Task t15_fatf_currently_reports_a_country_match_as_a_sanction_and_missing_country_as_empty(string? country, string? severity)
    {
        var scraper = new FatfScraper(new ManualTimeProvider(Now));
        var query = Query(scraper.SourceCode, new { highRisk = "AA", increasedMonitoring = "BB", listVersion = "fixture" });
        var result = await scraper.SearchAsync(query with { Subject = query.Subject with { Country = country } }, CancellationToken.None);
        Assert.Equal(severity is not null, result.HasMatches);
        if (severity is null)
        {
            Assert.Empty(result.Findings);
            Assert.False(result.IsPartial);
            return;
        }

        var finding = Assert.Single(result.Findings);
        Assert.Equal(country, finding.MatchedName);
        Assert.Equal(FindingTypes.Sanction, finding.FindingType);
        Assert.Equal(severity, finding.Severity);
    }

    [Fact]
    public void t15_sunat_ruc_checksum_and_status_mapping_are_separate_controls()
    {
        const string ruc = "20000000001";
        Assert.True(TaxIds.IsValidPeruRuc(ruc));
        Assert.False(TaxIds.IsValidPeruRuc("20000000002"));
        var payload = SunatResultMapper.Map(ruc,
            [new SunatField("Número de RUC:", [ruc + " - " + Company]),
             new SunatField("Estado del Contribuyente:", ["ACTIVO"]),
             new SunatField("Condición del Contribuyente:", ["HABIDO"])],
            "https://example.test/ruc", Now);
        Assert.Equal(Company, payload.LegalName);
        Assert.Null(SunatResultMapper.ToFinding(payload).Severity);
        Assert.Equal(Severities.High, SunatResultMapper.ToFinding(payload with { Condition = "NO HABIDO" }).Severity);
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
