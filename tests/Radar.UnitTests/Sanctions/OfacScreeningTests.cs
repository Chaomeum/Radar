using Microsoft.Extensions.Logging.Abstractions;
using Radar.Contracts;
using Radar.Sources;
using Radar.Sources.Sanctions;

namespace Radar.UnitTests.Sanctions;

public sealed class OfacScreeningTests
{
    [Fact]
    public async Task a_type_warning_survives_serialization_without_creating_a_finding()
    {
        using var scraper = new OfacScraper(new ListFactory(), TimeProvider.System, NullLogger<OfacScraper>.Instance);
        var result = await scraper.SearchAsync(new SourceQuery
        {
            SearchId = Guid.NewGuid(),
            ResultId = Guid.NewGuid(),
            TenantCode = "test",
            RequestedAt = DateTimeOffset.UtcNow,
            Subject = new SubjectDescriptor { Id = Guid.NewGuid(), Type = SubjectType.Company, Name = "Luz Rivera", Country = "AR" },
            Source = new SourceDescriptor { Code = "OFAC", TimeoutSeconds = 60, MaxConcurrency = 1, PayloadSchemaVersion = 1 },
            Settings = SourceSettings.Empty,
        }, CancellationToken.None);

        Assert.True(result.Payload.GetProperty("otherTypeNameMatch").GetBoolean());
        Assert.False(result.HasMatches);
        Assert.Empty(result.Findings);
        Assert.Equal(0, result.MatchCount);
    }

    private sealed class ListFactory : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(new ListHandler());
    }

    private sealed class ListHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var csv = request.RequestUri!.AbsoluteUri == OfacScraper.DefaultSdnUrl
                ? "123,Ana Sol Torres,individual,[DEMO]" : "123,1,aka,Luz Rivera,";
            return Task.FromResult(new HttpResponseMessage { Content = new StringContent(csv) });
        }
    }

    [Theory]
    [InlineData("Ana Sol Torres", SubjectType.Person, true, false)]
    [InlineData("Ana Sol Torres", SubjectType.Company, false, true)]
    [InlineData("Luz Rivera", SubjectType.Person, true, false)]
    [InlineData("Luz Rivera", SubjectType.Company, false, true)]
    [InlineData("Ana Torres", SubjectType.Company, false, false)]
    [InlineData("Grupo Norte", SubjectType.Person, false, true)]
    [InlineData("Grupo Norte", SubjectType.Company, true, false)]
    public void other_type_requires_an_exact_normalized_name_and_does_not_add_a_match(
        string name, SubjectType type, bool match, bool warning)
    {
        var entries = OfacSdnParser.Parse("123,\"TORRES, Ana Sol\",individual,[DEMO]\n124,Grupo Norte,-0-,[DEMO]", "123,1,aka,\"RIVERA, Luz\",");
        var list = SanctionsList.Build("OFAC", "SDN", "test", null, DateTimeOffset.UnixEpoch, entries);
        var subject = new SubjectDescriptor { Id = Guid.NewGuid(), Type = type, Name = name, Country = "AR" };

        Assert.Equal(match, SanctionsScreener.Screen(list, subject, 85, 25).Count > 0);
        Assert.Equal(warning, OfacScraper.HasOtherTypeName(list, subject));
    }
}
