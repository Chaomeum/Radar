using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Radar.IntegrationTests.Infrastructure;

namespace Radar.IntegrationTests;

/// <summary>A tenant never sees the screenings of another one.</summary>
[Collection(RadarCollection.Name)]
public sealed class TenantIsolationTests(RadarFixture fixture)
{
    [Fact]
    public async Task a_tenant_does_not_see_or_read_the_screenings_of_another_tenant()
    {
        var a = await fixture.SeedTenantAsync("iso-a");
        var b = await fixture.SeedTenantAsync("iso-b");
        using var client = fixture.Factory.CreateClient();

        using var created = await client.SendAsync(Screenings.Create(a.Application, a.Tenant, "Isolation Subject SA", "iso-1"));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        using var ownList = await client.SendAsync(Screenings.Get(a.Application, a.Tenant, "/api/v1/screenings"));
        using var otherList = await client.SendAsync(Screenings.Get(b.Application, b.Tenant, "/api/v1/screenings"));
        using var otherRead = await client.SendAsync(Screenings.Get(b.Application, b.Tenant, $"/api/v1/screenings/{id}"));

        Assert.Contains(id.ToString(), await ownList.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.DoesNotContain(id.ToString(), await otherList.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.NotFound, otherRead.StatusCode);
    }

    [Fact]
    public async Task an_application_cannot_act_for_a_tenant_it_is_not_linked_to()
    {
        var a = await fixture.SeedTenantAsync("link-a");
        var b = await fixture.SeedTenantAsync("link-b");
        using var client = fixture.Factory.CreateClient();

        using var response = await client.SendAsync(Screenings.Get(a.Application, b.Tenant, "/api/v1/screenings"));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }
}
