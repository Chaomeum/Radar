using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Radar.IntegrationTests.Infrastructure;

namespace Radar.IntegrationTests;

/// <summary>The screening reports how many sources the tenant chose and which ones did not apply to the subject.</summary>
[Collection(RadarCollection.Name)]
public sealed class ScreeningNotApplicableTests(RadarFixture fixture)
{
    private static readonly Guid SunatSourceId = Guid.Parse("50000000-0000-4000-8000-000000000003");

    [Fact]
    public async Task the_detail_lists_the_chosen_sources_that_do_not_apply_to_the_subject()
    {
        var caller = await fixture.SeedTenantAsync("napp");
        await fixture.ScalarAsync<int>(
            """
            INSERT INTO radar.tenant_sources (application_id, tenant_id, source_id, selected_at)
            SELECT a.id, t.id, @sourceId, SYSDATETIMEOFFSET()
            FROM radar.applications a CROSS JOIN radar.tenants t WHERE a.code = @application AND t.code = @tenant;
            SELECT 1;
            """,
            ("@sourceId", SunatSourceId),
            ("@application", caller.Application),
            ("@tenant", caller.Tenant));
        using var client = fixture.Factory.CreateClient();

        using var request = Screenings.Get(caller.Application, caller.Tenant, "/api/v1/screenings");
        request.Method = HttpMethod.Post;
        request.Content = JsonContent.Create(new
        {
            externalReference = "napp-1",
            subject = new { name = "Natural Person Example", type = "Person", country = "PE" },
        });
        using var created = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        using var read = await client.SendAsync(Screenings.Get(caller.Application, caller.Tenant, $"/api/v1/screenings/{id}"));
        var detail = await read.Content.ReadFromJsonAsync<JsonElement>();

        Assert.Equal(2, detail.GetProperty("selectedCount").GetInt32());
        Assert.Equal(1, detail.GetProperty("searches").GetArrayLength());
        var excluded = Assert.Single(detail.GetProperty("notApplicable").EnumerateArray());
        Assert.Equal("SUNAT", excluded.GetProperty("source").GetString());
        Assert.Equal("SubjectTypeNotSupported", excluded.GetProperty("reason").GetString());
    }
}
