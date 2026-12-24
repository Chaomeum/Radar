using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Radar.IntegrationTests.Infrastructure;

namespace Radar.IntegrationTests;

/// <summary>An error is <c>application/problem+json</c> with the stable <c>code</c>, a <c>type</c> and the <c>instance</c> the contract documents.</summary>
[Collection(RadarCollection.Name)]
public sealed class ProblemDetailsContractTests(RadarFixture fixture)
{
    [Fact]
    public async Task a_missing_screening_returns_a_problem_with_code_type_and_instance()
    {
        var seed = await fixture.SeedTenantAsync("problem-a");
        using var client = fixture.Factory.CreateClient();
        var path = $"/api/v1/screenings/{Guid.NewGuid()}";

        using var response = await client.SendAsync(Screenings.Get(seed.Application, seed.Tenant, path));
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("SCREENING_NOT_FOUND", problem.GetProperty("code").GetString());
        Assert.Equal(404, problem.GetProperty("status").GetInt32());
        Assert.StartsWith("https://", problem.GetProperty("type").GetString(), StringComparison.Ordinal);
        Assert.Equal(path, problem.GetProperty("instance").GetString());
        Assert.False(string.IsNullOrWhiteSpace(problem.GetProperty("traceId").GetString()));
    }
}
