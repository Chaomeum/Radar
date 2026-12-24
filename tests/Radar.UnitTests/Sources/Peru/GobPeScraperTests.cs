using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Radar.Contracts;
using Radar.Sources;
using Radar.Sources.Classification;
using Radar.Sources.Peru;
using Radar.UnitTests.Support;

namespace Radar.UnitTests.Sources.Peru;

public sealed class GobPeScraperTests
{
    private const string Results = """
        {"data":{"attributes":{"total_count":3,"results":[
        {"id":"1","name_with_parent":"Fiscalía acusa a Cosapi de corrupción en obra pública","publication":" 7 de agosto de 2026 - 12:00 a. m.",
         "group_type":"Nota de prensa","content_sub_title_card":"MPFN - Ministerio Público",
         "content":"La Fiscalía acusó a <strong>Cosapi</strong> de corrupción y soborno de funcionarios.",
         "url":"<a class=\"x\" href=\"/institucion/mpfn/noticias/1-fiscalia-acusa\">t</a>"},
        {"id":"2","name_with_parent":"Cosapi inaugura nueva sede","publication":"1 de abril de 2026","group_type":"Nota de prensa",
         "content_sub_title_card":"MTC","content":"<strong>Cosapi</strong> inauguró una sede.","url":"<a href=\"/institucion/mtc/noticias/2-sede\">t</a>"},
        {"id":"3","name_with_parent":"Plan de obras del distrito","publication":"1 de abril de 2026","group_type":"Informes",
         "content_sub_title_card":"MUNI","content":"Sin relación.","url":"<a href=\"/institucion/muni/informes/3-plan\">t</a>"}
        ]}}}
        """;

    private static readonly RiskCategoryDescriptor PepLink = new()
    {
        Number = 5,
        Code = "GovernmentPepLinks",
        Name = "Government and PEP links",
        Definition = "Links with the government.",
        DefaultSeverity = Severities.Low,
        Terms = [new RiskTermDescriptor { Language = "es", Term = "ministro" }],
    };

    private const string ThreeAgencies = """
        {"data":{"attributes":{"total_count":3,"results":[
        {"id":"1","name_with_parent":"Fiscalía acusa a Cosapi de corrupción","publication":"7 de agosto de 2026","group_type":"Nota de prensa",
         "content_sub_title_card":"MPFN - Ministerio Público","content":"La Fiscalía acusó a Cosapi de corrupción.","url":"<a href=\"/institucion/mpfn/noticias/1\">t</a>"},
        {"id":"2","name_with_parent":"FISCALÍA ACUSA A COSAPI DE CORRUPCIÓN.","publication":"7 de agosto de 2026","group_type":"Nota de prensa",
         "content_sub_title_card":"MININTER","content":"La Fiscalía acusó a Cosapi de corrupción.","url":"<a href=\"/institucion/mininter/noticias/2\">t</a>"},
        {"id":"3","name_with_parent":"Fiscalía acusa a  Cosapi de corrupción","publication":"7 de agosto de 2026","group_type":"Nota de prensa",
         "content_sub_title_card":"Poder Judicial","content":"La Fiscalía acusó a Cosapi de corrupción.","url":"<a href=\"/institucion/pj/noticias/3\">t</a>"}
        ]}}}
        """;

    private const string MinisterOnly = """
        {"data":{"attributes":{"total_count":1,"results":[
        {"id":"1","name_with_parent":"Cosapi se reúne con el ministro de Transportes","publication":"7 de agosto de 2026","group_type":"Nota de prensa",
         "content_sub_title_card":"MTC","content":"Cosapi se reunió con el ministro.","url":"<a href=\"/institucion/mtc/noticias/1\">t</a>"}
        ]}}}
        """;

    private static readonly RiskCategoryDescriptor Corruption = new()
    {
        Number = 1,
        Code = "Corruption",
        Name = "Corruption",
        Definition = "Bribery and corruption.",
        DefaultSeverity = Severities.High,
        Terms = [new RiskTermDescriptor { Language = "es", Term = "corrupción" }, new RiskTermDescriptor { Language = "es", Term = "soborno" }],
    };

    [Fact]
    public void the_spanish_publication_date_is_read()
    {
        Assert.Equal(new DateOnly(2002, 8, 27), GobPeScraper.ParseDate("27 de agosto de 2002 - 12:00 a. m."));
        Assert.Equal(new DateOnly(2026, 10, 12), GobPeScraper.ParseDate(" 12 de octubre de 2026"));
        Assert.Null(GobPeScraper.ParseDate("sin fecha"));
    }

    [Fact]
    public async Task only_the_adverse_publication_that_mentions_the_subject_becomes_a_finding()
    {
        var result = await RunAsync(new TaxonomyRiskClassifier(), previous: null);

        Assert.True(result.HasMatches);
        Assert.All(result.Findings, finding => Assert.Equal("https://gob.test/institucion/mpfn/noticias/1-fiscalia-acusa", finding.Url));
        Assert.Contains("2 publication(s) mention", result.Summary);
    }

    [Fact]
    public async Task a_live_search_stores_the_classification_key_and_the_next_search_reuses_the_classification()
    {
        var first = new CountingRiskClassifier();
        var live = await RunAsync(first, previous: null);
        var keys = live.Payload.GetProperty("publications").EnumerateArray().Select(publication => publication.GetProperty("classificationKey").GetString()).ToList();

        Assert.Equal(2, first.Calls);
        Assert.Equal(2, keys.Count);
        Assert.All(keys, key => Assert.Matches("^[0-9a-f]{64}$", key));

        var second = new CountingRiskClassifier();
        var reused = await RunAsync(second, new PreviousResultDescriptor
        {
            RetrievedAt = live.Payload.GetProperty("retrievedAt").GetDateTimeOffset(),
            PayloadSchemaVersion = live.PayloadSchemaVersion,
            Payload = live.Payload,
            Mode = ReuseMode.On,
        });

        Assert.Equal(0, second.Calls);
        Assert.Equal(keys, reused.Payload.GetProperty("publications").EnumerateArray().Select(publication => publication.GetProperty("classificationKey").GetString()));
        Assert.Equal(
            live.Findings.Select(finding => (finding.RiskCategory, finding.Severity, finding.Involvement, finding.EventDate, finding.Url)),
            reused.Findings.Select(finding => (finding.RiskCategory, finding.Severity, finding.Involvement, finding.EventDate, finding.Url)));
    }

    [Fact]
    public async Task the_same_release_published_by_three_agencies_is_one_finding_that_keeps_every_url()
    {
        var result = await RunAsync(new TaxonomyRiskClassifier(), previous: null, ThreeAgencies);

        Assert.Equal(1, result.MatchCount);
        Assert.All(result.Findings, finding =>
        {
            Assert.Contains("MPFN", finding.Description, StringComparison.Ordinal);
            Assert.Contains("MININTER", finding.Description, StringComparison.Ordinal);
            Assert.Contains("Poder Judicial", finding.Description, StringComparison.Ordinal);
        });
        var fact = Assert.Single(result.Payload.GetProperty("facts").EnumerateArray());
        Assert.Equal(3, fact.GetProperty("urls").GetArrayLength());
        Assert.Equal(3, fact.GetProperty("institutions").GetArrayLength());
        Assert.Equal(1, result.Payload.GetProperty("conduct").GetInt32());
    }

    [Fact]
    public async Task a_government_link_is_reported_but_not_counted_as_conduct()
    {
        var result = await RunAsync(new TaxonomyRiskClassifier(), previous: null, MinisterOnly, [PepLink]);

        Assert.Equal(1, result.MatchCount);
        Assert.Equal(0, result.Payload.GetProperty("conduct").GetInt32());
        Assert.Equal(1, result.Payload.GetProperty("governmentLinks").GetInt32());
        Assert.Equal("GovernmentPepLinks", Assert.Single(result.Findings).RiskCategory);
    }

    private static async Task<SourceScrapeResult> RunAsync(IRiskClassifier classifier, PreviousResultDescriptor? previous, string? results = null, IReadOnlyList<RiskCategoryDescriptor>? taxonomy = null)
    {
        var body = results ?? Results;
        var factory = new StubFactory(new StubHandler(request => request.RequestUri!.AbsolutePath == "/busquedas.json"
            ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") }
            : new HttpResponseMessage(HttpStatusCode.NotFound)));
        var scraper = new GobPeScraper(factory, TimeProvider.System, classifier, NullLogger<GobPeScraper>.Instance);
        using var settings = JsonDocument.Parse("""{"baseUrl":"https://gob.test","usesRiskTaxonomy":true}""");

        return await scraper.SearchAsync(
            new SourceQuery
            {
                SearchId = Guid.NewGuid(),
                ResultId = Guid.NewGuid(),
                TenantCode = "t",
                RequestedAt = DateTimeOffset.UtcNow,
                Subject = new SubjectDescriptor { Id = Guid.NewGuid(), Type = SubjectType.Company, Name = "Cosapi", Country = "PE" },
                Source = new SourceDescriptor { Code = GobPeScraper.Code, TimeoutSeconds = 60, MaxConcurrency = 1, PayloadSchemaVersion = 1, Settings = settings.RootElement.Clone() },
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
