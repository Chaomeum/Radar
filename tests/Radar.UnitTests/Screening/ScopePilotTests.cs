using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Radar.Api.Domain.Screening;
using Radar.Api.Infrastructure.Persistence;
using Radar.Api.Screening;
using Radar.Contracts;
using Radar.Sources;
using Radar.Sources.Sanctions;
using Radar.UnitTests.Support;

namespace Radar.UnitTests.Screening;

/// <summary>Fixed list responses only. The labels describe identity independently of the scraper's candidate.</summary>
public sealed class ScopePilotTests
{
    private sealed record Case(string Id, string Name, SubjectType Type, string Ofac, string Finra);

    private static readonly Case[] Cases =
    [
        new("exact", "Ana Sol Torres", SubjectType.Person, "positive", "negative"),
        new("alias", "Luz Rivera", SubjectType.Person, "positive", "negative"),
        new("wrong-type", "Ana Sol Torres", SubjectType.Company, "warning", "negative"),
        new("foreign", "Acme Securities", SubjectType.Company, "negative", "positive"),
        new("homonym", "Acme Securities", SubjectType.Company, "negative", "homonym"),
        new("clean", "Bosque Digital", SubjectType.Company, "negative", "negative"),
        new("unrelated", "Victoria Paredes", SubjectType.Person, "negative", "negative"),
        new("outage", "Costa Mar", SubjectType.Company, "negative", "negative"),
    ];

    [Fact]
    public async Task compare_scopes_on_the_same_labelled_population()
    {
        Source[] catalog =
        [
            CatalogSources.Ofac(),
            new() { Id = Guid.NewGuid(), Code = "FINRA", Country = "US", Name = "FINRA",
                Description = "Fixture", Category = "Test", SubjectTypes = "Person,Company" },
        ];
        var rows = new List<object>();
        foreach (var item in Cases)
        {
            foreach (var scope in new[] { SearchScope.Recommended, SearchScope.Exhaustive, SearchScope.Custom })
            {
                var input = ScreeningInput.From(new CreateScreeningRequest
                {
                    Scope = scope,
                    Sources = scope == SearchScope.Custom ? ["FINRA"] : null,
                    Subject = new ScreeningSubjectInput
                    {
                        Name = item.Name, Type = item.Type, Country = "PE",
                        TaxId = item.Id switch { "foreign" => "20000000001", "homonym" => "20000000002", _ => null },
                    },
                }, null);
                var selected = SourceSelection.Resolve(catalog, input.Sources);
                var plan = SearchPlanner.Plan(input.Type, input.Country, input.TaxId, selected, new Dictionary<Guid, Guid>(), scope: scope);
                var excluded = SearchPlanner.NotApplicable(input.Type, input.Country, selected, scope);
                Assert.Equal(selected.Count, plan.Count + excluded.Count);
                foreach (var source in catalog)
                {
                    var expected = source.Code == "OFAC" ? item.Ofac : item.Finra;
                    var status = "NotSelected";
                    int? matches = null;
                    string? review = null;
                    string? error = null;
                    var planned = plan.SingleOrDefault(p => p.Source == source);
                    if (planned is not null)
                    {
                        Assert.Equal(SearchStatus.Pending, planned.Status);
                        var subject = input.SubjectFor(Guid.NewGuid(), source);
                        if (source.Code == "FINRA")
                        {
                            Assert.Equal("PE", subject.Country);
                            Assert.Null(subject.TaxId);
                        }

                        try
                        {
                            var result = await RunAsync(source.Code, subject, item.Id == "outage");
                            Assert.False(result.IsPartial);
                            Assert.Equal(result.MatchCount, result.Findings.Count);
                            matches = result.MatchCount;
                            status = "Completed";
                            review = Project(source.Code, result).ReviewCode;
                            if (matches > 0)
                            {
                                Assert.Equal("VerifyIdentity", review);
                            }
                        }
                        catch (SourceException ex) when (item.Id == "outage" && source.Code == "FINRA")
                        {
                            status = "Failed";
                            error = ex.ErrorCode;
                        }
                    }
                    else if (excluded.Any(e => e.Source == source.Code))
                    {
                        status = "Excluded";
                    }

                    var expectedStatus = (scope, source.Code) switch
                    {
                        (SearchScope.Recommended, "FINRA") => "Excluded",
                        (SearchScope.Custom, "OFAC") => "NotSelected",
                        (_, "FINRA") when item.Id == "outage" => "Failed",
                        _ => "Completed",
                    };
                    Assert.Equal(expectedStatus, status);
                    if (status == "Failed")
                    {
                        Assert.Equal(SearchErrorCodes.SourceUnavailable, error);
                        Assert.Null(matches);
                    }

                    if (status == "Completed")
                    {
                        Assert.Equal(expected == "warning", review == "VerifySubjectType");
                        // The homonym is a measured false candidate, not an expected true positive.
                        if (expected != "homonym")
                        {
                            Assert.Equal(expected == "positive" ? 1 : 0, matches);
                        }
                    }

                    rows.Add(new { caseId = item.Id, scope, source = source.Code, expected, status, matches, review, error });
                }
            }
        }

        if (Environment.GetEnvironmentVariable("RADAR_T23_EXPORT") is { Length: > 0 } path)
        {
            await File.WriteAllTextAsync(path, JsonSerializer.Serialize(rows));
        }
    }

    private static SourceResultView Project(string code, SourceScrapeResult result)
    {
        var findings = result.Findings.Select(f => new FindingView(Guid.NewGuid(), f.FindingType, f.RiskCategory,
            f.Severity, f.Criterion, f.Involvement, f.ClassifierVersion, f.Relevance, f.MatchedName, f.MatchedDocument,
            f.Score, f.Description, f.EventDate, f.Amount, f.Url).ForSource(code)).ToList();
        var view = new ResultView(Guid.NewGuid(), result.HasMatches, result.MatchCount, result.Summary,
            DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, result.PayloadSchemaVersion, result.Payload, findings, [], result.IsPartial);
        return new SourceResultView(code, code, "Sanctions", SearchStatus.Completed, false, null, null, view);
    }

    private static async Task<SourceScrapeResult> RunAsync(string code, SubjectDescriptor subject, bool outage)
    {
        var factory = new FixtureFactory(outage);
        using var ofac = new OfacScraper(factory, TimeProvider.System, NullLogger<OfacScraper>.Instance);
        ISourceScraper scraper = code == "OFAC" ? ofac : new FinraScraper(factory, TimeProvider.System);
        return await scraper.SearchAsync(new SourceQuery
        {
            SearchId = Guid.NewGuid(), ResultId = Guid.NewGuid(), TenantCode = "test", RequestedAt = DateTimeOffset.UtcNow,
            Subject = subject, Settings = SourceSettings.Empty,
            Source = new SourceDescriptor { Code = code, TimeoutSeconds = 60, MaxConcurrency = 1, PayloadSchemaVersion = 1 },
        }, CancellationToken.None);
    }

    private sealed class FixtureFactory(bool outage) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(new Handler(outage));
    }

    private sealed class Handler(bool outage) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var uri = request.RequestUri!;
            if (outage && uri.Host == "api.brokercheck.finra.org")
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
            }

            var body = uri.AbsoluteUri switch
            {
                OfacScraper.DefaultSdnUrl => "123,Ana Sol Torres,individual,[DEMO]",
                OfacScraper.DefaultAltUrl => "123,1,aka,Luz Rivera,",
                _ when uri.AbsolutePath == "/search/individual" => """{"hits":{"hits":[]}}""",
                _ when uri.AbsolutePath == "/search/firm" =>
                    """{"hits":{"hits":[{"_source":{"firm_name":"ACME SECURITIES","firm_source_id":"361","firm_disclosure_fl":"Y"}},{"_source":{"firm_name":"BOSQUE DIGITAL","firm_source_id":"2","firm_disclosure_fl":"N"}}]}}""",
                _ => throw new InvalidOperationException("Unexpected request"),
            };
            return Task.FromResult(new HttpResponseMessage { Content = new StringContent(body) });
        }
    }
}
