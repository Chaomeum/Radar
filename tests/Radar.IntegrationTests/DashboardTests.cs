using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Radar.IntegrationTests.Infrastructure;
using Radar.IntegrationTests.Monitoring;

namespace Radar.IntegrationTests;

/// <summary>The home of a client counts only its own suppliers.</summary>
[Collection(RadarCollection.Name)]
public sealed class DashboardTests(RadarFixture fixture)
{
    [Fact]
    public async Task the_dashboard_counts_the_suppliers_of_the_tenant_only()
    {
        var a = await fixture.SeedTenantAsync("dash-a");
        var b = await fixture.SeedTenantAsync("dash-b");
        using var client = fixture.Factory.CreateClient();
        await MonitoringTestData.CreateSuppliersAsync(client, a.Application, a.Tenant, 3);
        await MonitoringTestData.CreateSuppliersAsync(client, b.Application, b.Tenant, 1);

        using var response = await client.SendAsync(Screenings.Get(a.Application, a.Tenant, "/api/v1/dashboard"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(3, body.GetProperty("suppliersActive").GetInt32());
        Assert.Equal(3, body.GetProperty("suppliersNotScreened").GetInt32());
        Assert.False(body.GetProperty("monitoringEnabled").GetBoolean());
        Assert.Equal(0, body.GetProperty("unreadNotifications").GetInt32());
        Assert.Equal(0, body.GetProperty("recentFindings").GetArrayLength());
    }
}
