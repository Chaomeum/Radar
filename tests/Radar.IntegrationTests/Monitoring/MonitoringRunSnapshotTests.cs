using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Radar.IntegrationTests.Infrastructure;

namespace Radar.IntegrationTests.Monitoring;

/// <summary>Each run keeps the frequency and scope its schedule had when it started, and deleting a schedule keeps its history (ADR 0010).</summary>
[Collection(RadarCollection.Name)]
public sealed class MonitoringRunSnapshotTests(RadarFixture fixture)
{
    private const string Schedules = "/api/v1/monitoring/schedules";

    [Fact]
    public async Task a_run_keeps_the_frequency_and_scope_of_its_schedule_when_it_started()
    {
        var a = await fixture.SeedTenantAsync("snap-edit");
        using var client = fixture.Factory.CreateClient();
        await MonitoringTestData.CreateSuppliersAsync(client, a.Application, a.Tenant, 1);
        var id = await CreateAsync(client, a, Body("Critical", "Daily", new { all = false, countries = new[] { "PE" } }));

        var runId = await RunNowAsync(client, a, id);
        using var edited = await client.SendAsync(SupplierRequests.Json(HttpMethod.Put, a.Application, a.Tenant, $"{Schedules}/{id}", Body("Critical", "Monthly", new { all = true })));
        edited.EnsureSuccessStatusCode();

        Assert.Equal("Daily", await fixture.ScalarAsync<string>("SELECT schedule_frequency FROM radar.monitoring_runs WHERE id = @r", ("@r", runId)));
        Assert.False(await fixture.ScalarAsync<bool>("SELECT schedule_scope_all FROM radar.monitoring_runs WHERE id = @r", ("@r", runId)));
        Assert.Contains("PE", await fixture.ScalarAsync<string>("SELECT schedule_scope_filter FROM radar.monitoring_runs WHERE id = @r", ("@r", runId)), StringComparison.Ordinal);
    }

    [Fact]
    public async Task a_scheduled_run_stores_the_snapshot_and_a_run_without_schedule_leaves_it_empty()
    {
        var a = await fixture.SeedTenantAsync("snap-sched");
        using var client = fixture.Factory.CreateClient();
        await MonitoringTestData.CreateSuppliersAsync(client, a.Application, a.Tenant, 1);
        var tenantId = await MonitoringTestData.TenantIdAsync(fixture, a.Tenant);
        var id = await CreateAsync(client, a, Body("Weekly", "Weekly", new { all = true }));
        await MonitoringTestData.ExecuteAsync(fixture, "UPDATE radar.monitoring_schedules SET next_run_at = DATEADD(MINUTE, -5, SYSDATETIMEOFFSET()) WHERE id = @id", ("@id", id));

        await MonitoringTestData.NewScheduler(fixture).RunOnceAsync(CancellationToken.None);

        Assert.Equal(1, await fixture.ScalarAsync<int>("SELECT COUNT(*) FROM radar.monitoring_runs WHERE tenant_id = @t AND schedule_id = @s AND schedule_frequency = N'Weekly' AND schedule_scope_all = 1", ("@t", tenantId), ("@s", id)));
        await MonitoringTestData.ExecuteAsync(fixture, "UPDATE radar.monitoring_runs SET status = N'Completed' WHERE tenant_id = @t", ("@t", tenantId));
        using var manual = await client.SendAsync(SupplierRequests.Json(HttpMethod.Post, a.Application, a.Tenant, "/api/v1/monitoring/runs", new { }));
        Assert.Equal(HttpStatusCode.Accepted, manual.StatusCode);
        Assert.Equal(1, await fixture.ScalarAsync<int>("SELECT COUNT(*) FROM radar.monitoring_runs WHERE tenant_id = @t AND schedule_id IS NULL AND schedule_frequency IS NULL AND schedule_scope_all IS NULL AND schedule_scope_filter IS NULL", ("@t", tenantId)));
    }

    [Fact]
    public async Task a_deleted_schedule_keeps_its_runs_and_disappears_everywhere_else()
    {
        var a = await fixture.SeedTenantAsync("snap-delete");
        using var client = fixture.Factory.CreateClient();
        await MonitoringTestData.CreateSuppliersAsync(client, a.Application, a.Tenant, 1);
        var tenantId = await MonitoringTestData.TenantIdAsync(fixture, a.Tenant);
        var id = await CreateAsync(client, a, Body("Gone", "Daily", new { all = true }));
        var runId = await RunNowAsync(client, a, id);
        await MonitoringTestData.ExecuteAsync(fixture, "UPDATE radar.monitoring_runs SET status = N'Completed' WHERE id = @r", ("@r", runId));
        await MonitoringTestData.ExecuteAsync(fixture, "UPDATE radar.monitoring_schedules SET next_run_at = DATEADD(MINUTE, -5, SYSDATETIMEOFFSET()) WHERE id = @id", ("@id", id));

        using var deleted = await client.SendAsync(SupplierRequests.Json(HttpMethod.Delete, a.Application, a.Tenant, $"{Schedules}/{id}", new { }));
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);

        Assert.Equal(id, await fixture.ScalarAsync<Guid>("SELECT schedule_id FROM radar.monitoring_runs WHERE id = @r", ("@r", runId)));
        Assert.Equal(1, await fixture.ScalarAsync<int>("SELECT COUNT(*) FROM radar.monitoring_schedules WHERE id = @id AND deleted_at IS NOT NULL", ("@id", id)));
        using var get = await client.SendAsync(Screenings.Get(a.Application, a.Tenant, $"{Schedules}/{id}"));
        Assert.Equal(HttpStatusCode.NotFound, get.StatusCode);
        using var list = await client.SendAsync(Screenings.Get(a.Application, a.Tenant, Schedules));
        Assert.Empty((await list.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("content").EnumerateArray());
        using var again = await client.SendAsync(SupplierRequests.Json(HttpMethod.Delete, a.Application, a.Tenant, $"{Schedules}/{id}", new { }));
        Assert.Equal(HttpStatusCode.NotFound, again.StatusCode);

        await MonitoringTestData.NewScheduler(fixture).RunOnceAsync(CancellationToken.None);
        Assert.Equal(1, await fixture.ScalarAsync<int>("SELECT COUNT(*) FROM radar.monitoring_runs WHERE tenant_id = @t", ("@t", tenantId)));
    }

    [Fact]
    public async Task a_new_schedule_can_reuse_the_name_of_a_deleted_one()
    {
        var a = await fixture.SeedTenantAsync("snap-name");
        using var client = fixture.Factory.CreateClient();
        var id = await CreateAsync(client, a, Body("Reused", "Daily", new { all = true }));
        using var deleted = await client.SendAsync(SupplierRequests.Json(HttpMethod.Delete, a.Application, a.Tenant, $"{Schedules}/{id}", new { }));
        deleted.EnsureSuccessStatusCode();

        var second = await CreateAsync(client, a, Body("Reused", "Daily", new { all = true }));

        Assert.NotEqual(id, second);
    }

    [Fact]
    public async Task a_deleted_default_schedule_does_not_block_a_new_default()
    {
        var a = await fixture.SeedTenantAsync("snap-default");
        using var client = fixture.Factory.CreateClient();
        await MonitoringTestData.EnableAsync(client, a.Application, a.Tenant, notifyOnlyOnChanges: false);
        using var list = await client.SendAsync(Screenings.Get(a.Application, a.Tenant, Schedules));
        var general = (await list.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("content").EnumerateArray().Single().GetProperty("id").GetGuid();
        using var deleted = await client.SendAsync(SupplierRequests.Json(HttpMethod.Delete, a.Application, a.Tenant, $"{Schedules}/{general}", new { }));
        deleted.EnsureSuccessStatusCode();

        await MonitoringTestData.EnableAsync(client, a.Application, a.Tenant, notifyOnlyOnChanges: false);

        using var after = await client.SendAsync(Screenings.Get(a.Application, a.Tenant, Schedules));
        var current = (await after.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("content").EnumerateArray().Single();
        Assert.NotEqual(general, current.GetProperty("id").GetGuid());
        Assert.True(current.GetProperty("isDefault").GetBoolean());
    }

    private static object Body(string name, string frequency, object scope) => new
    {
        name,
        enabled = true,
        frequency,
        timeOfDay = "03:00",
        timeZone = "UTC",
        dayOfWeek = 1,
        dayOfMonth = 1,
        scope,
    };

    private static async Task<Guid> CreateAsync(HttpClient client, (string Application, string Tenant) caller, object body)
    {
        using var response = await client.SendAsync(SupplierRequests.Json(HttpMethod.Post, caller.Application, caller.Tenant, Schedules, body));
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    private static async Task<Guid> RunNowAsync(HttpClient client, (string Application, string Tenant) caller, Guid scheduleId)
    {
        using var response = await client.SendAsync(SupplierRequests.Json(HttpMethod.Post, caller.Application, caller.Tenant, $"{Schedules}/{scheduleId}/run", new { }));
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }
}
