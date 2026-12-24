using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Radar.Contracts;
using Radar.IntegrationTests.Infrastructure;

namespace Radar.IntegrationTests.Screening;

/// <summary>
/// With <c>Radar:Outbox:SlowSources:Enabled</c> the searches of the slow sources (AM and GOBPE by default) go to the topic of
/// the <c>Slow</c> profile, so they no longer hold the head of the <c>Http</c> partitions (ADR 0011 step 5).
/// </summary>
[Collection(RadarCollection.Name)]
public sealed class SlowSourcesRoutingTests(RadarFixture fixture)
{
    [Fact]
    public async Task with_the_option_off_the_slow_sources_are_published_to_the_http_topic()
    {
        var searches = await CreateScreeningAsync(fixture.Factory, "slow-off");

        Assert.Equal(Topics.SearchRequested(ExecutionProfile.Http), searches["AM"].Topic);
        Assert.Equal(Topics.SearchRequested(ExecutionProfile.Http), searches["GOBPE"].Topic);
        Assert.Equal(Topics.SearchRequested(ExecutionProfile.Http), searches["OFAC"].Topic);
    }

    [Fact]
    public async Task with_the_option_on_the_slow_sources_are_published_to_the_slow_topic_and_the_rest_to_http()
    {
        await using var factory = fixture.Factory.WithWebHostBuilder(builder => builder.UseSetting("Radar:Outbox:SlowSources:Enabled", "true"));

        var searches = await CreateScreeningAsync(factory, "slow-on");

        Assert.Equal((Topics.SearchRequested(ExecutionProfile.Slow), nameof(ExecutionProfile.Slow)), searches["AM"]);
        Assert.Equal((Topics.SearchRequested(ExecutionProfile.Slow), nameof(ExecutionProfile.Slow)), searches["GOBPE"]);
        Assert.Equal((Topics.SearchRequested(ExecutionProfile.Http), nameof(ExecutionProfile.Http)), searches["OFAC"]);
    }

    /// <summary>Creates a screening for a tenant that chose OFAC, AM and GOBPE; returns the topic and profile of each search.</summary>
    private async Task<Dictionary<string, (string? Topic, string? Profile)>> CreateScreeningAsync(WebApplicationFactory<Program> factory, string suffix)
    {
        var caller = await fixture.SeedTenantAsync(suffix);
        await fixture.ScalarAsync<int>(
            """
            INSERT INTO radar.tenant_sources (application_id, tenant_id, source_id, selected_at)
            SELECT a.id, t.id, s.id, SYSDATETIMEOFFSET()
            FROM radar.applications a, radar.tenants t, radar.sources s
            WHERE a.code = @application AND t.code = @tenant AND s.code IN (N'AM', N'GOBPE');
            SELECT @@ROWCOUNT;
            """,
            ("@application", caller.Application),
            ("@tenant", caller.Tenant));
        using var client = factory.CreateClient();

        using var created = await client.SendAsync(Screenings.Create(caller.Application, caller.Tenant, "Slow Routing SAC", suffix));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        using var read = await client.SendAsync(Screenings.Get(caller.Application, caller.Tenant, $"/api/v1/screenings/{id}"));
        var screening = await read.Content.ReadFromJsonAsync<JsonElement>();
        return screening.GetProperty("searches").EnumerateArray().ToDictionary(
            search => search.GetProperty("source").GetString()!,
            search => (search.GetProperty("topic").GetString(), search.GetProperty("executionProfile").GetString()));
    }
}
