using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Radar.IntegrationTests.Infrastructure;

namespace Radar.IntegrationTests.Monitoring;

/// <summary>Several monitoring schedules per client: CRUD, limits, scope, isolation, the scheduler and the runs of each schedule.</summary>
[Collection(RadarCollection.Name)]
public sealed class MonitoringSchedulesTests(RadarFixture fixture)
{
    private const string Schedules = "/api/v1/monitoring/schedules";

    [Fact]
    public async Task the_settings_of_v1_are_the_general_schedule()
    {
        var a = await fixture.SeedTenantAsync("sch-general");
        using var client = fixture.Factory.CreateClient();
        await MonitoringTestData.EnableAsync(client, a.Application, a.Tenant, notifyOnlyOnChanges: true);

        var page = await ListAsync(client, a);

        var general = Assert.Single(page);
        Assert.Equal("General", general.GetProperty("name").GetString());
        Assert.True(general.GetProperty("isDefault").GetBoolean());
        Assert.True(general.GetProperty("enabled").GetBoolean());
        Assert.True(general.GetProperty("scope").GetProperty("all").GetBoolean());
        Assert.NotEqual(JsonValueKind.Null, general.GetProperty("nextRunAt").ValueKind);
    }

    [Fact]
    public async Task a_schedule_is_created_read_replaced_and_deleted_and_its_name_is_unique()
    {
        var a = await fixture.SeedTenantAsync("sch-crud");
        using var client = fixture.Factory.CreateClient();

        using var created = await client.SendAsync(SupplierRequests.Json(HttpMethod.Post, a.Application, a.Tenant, Schedules, Body("Critical")));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var view = await created.Content.ReadFromJsonAsync<JsonElement>();
        var id = view.GetProperty("id").GetGuid();
        Assert.False(view.GetProperty("notifyOnlyOnChanges").GetBoolean());
        Assert.False(view.GetProperty("isDefault").GetBoolean());

        using var duplicate = await client.SendAsync(SupplierRequests.Json(HttpMethod.Post, a.Application, a.Tenant, Schedules, Body("critical")));
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        Assert.Equal("SCHEDULE_NAME_TAKEN", (await duplicate.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());

        using var invalid = await client.SendAsync(SupplierRequests.Json(HttpMethod.Post, a.Application, a.Tenant, Schedules, Body(new string('x', 81))));
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);

        using var replaced = await client.SendAsync(SupplierRequests.Json(HttpMethod.Put, a.Application, a.Tenant, $"{Schedules}/{id}", Body("Critical weekly", frequency: "Weekly")));
        Assert.Equal(HttpStatusCode.OK, replaced.StatusCode);
        Assert.Equal("Critical weekly", (await replaced.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("name").GetString());

        using var deleted = await client.SendAsync(SupplierRequests.Json(HttpMethod.Delete, a.Application, a.Tenant, $"{Schedules}/{id}", new { }));
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        using var gone = await client.SendAsync(Screenings.Get(a.Application, a.Tenant, $"{Schedules}/{id}"));
        Assert.Equal(HttpStatusCode.NotFound, gone.StatusCode);
    }

    [Fact]
    public async Task a_client_cannot_have_more_schedules_than_the_limit()
    {
        var a = await fixture.SeedTenantAsync("sch-limit");
        using var client = fixture.Factory.CreateClient();
        for (var i = 0; i < 20; i++)
        {
            using var ok = await client.SendAsync(SupplierRequests.Json(HttpMethod.Post, a.Application, a.Tenant, Schedules, Body($"Schedule {i}")));
            Assert.Equal(HttpStatusCode.Created, ok.StatusCode);
        }

        using var over = await client.SendAsync(SupplierRequests.Json(HttpMethod.Post, a.Application, a.Tenant, Schedules, Body("One more")));

        Assert.Equal(HttpStatusCode.Conflict, over.StatusCode);
        Assert.Equal("SCHEDULE_LIMIT_REACHED", (await over.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
    }

    [Fact]
    public async Task schedules_are_isolated_by_tenant_and_a_read_only_caller_cannot_write()
    {
        var a = await fixture.SeedTenantAsync("sch-iso-a");
        var b = await fixture.SeedTenantAsync("sch-iso-b");
        using var client = fixture.Factory.CreateClient();
        using var created = await client.SendAsync(SupplierRequests.Json(HttpMethod.Post, a.Application, a.Tenant, Schedules, Body("Mine")));
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        using var other = await client.SendAsync(Screenings.Get(b.Application, b.Tenant, $"{Schedules}/{id}"));
        Assert.Equal(HttpStatusCode.NotFound, other.StatusCode);
        Assert.Empty(await ListAsync(client, b));

        using var readOnly = SupplierRequests.Json(HttpMethod.Post, a.Application, a.Tenant, Schedules, Body("Nope"));
        readOnly.Headers.Remove("X-Radar-Roles");
        readOnly.Headers.Add("X-Radar-Roles", "Screenings.Read");
        using var denied = await client.SendAsync(readOnly);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
    }

    [Fact]
    public async Task the_preview_counts_the_suppliers_of_a_scope()
    {
        var a = await fixture.SeedTenantAsync("sch-preview");
        using var client = fixture.Factory.CreateClient();
        await MonitoringTestData.CreateSuppliersAsync(client, a.Application, a.Tenant, 3);

        Assert.Equal(3, await PreviewAsync(client, a, "all=true"));
        Assert.Equal(3, await PreviewAsync(client, a, "countries=PE"));
        Assert.Equal(0, await PreviewAsync(client, a, "countries=CO"));
    }

    [Fact]
    public async Task the_scheduler_runs_only_the_due_schedules_with_their_scope_and_the_runs_can_be_filtered()
    {
        var a = await fixture.SeedTenantAsync("sch-sched");
        using var client = fixture.Factory.CreateClient();
        await MonitoringTestData.CreateSuppliersAsync(client, a.Application, a.Tenant, 3);
        var tenantId = await MonitoringTestData.TenantIdAsync(fixture, a.Tenant);
        var due = await CreateAsync(client, a, Body("Due", scope: new { all = false, countries = new[] { "PE" } }));
        var later = await CreateAsync(client, a, Body("Later", scope: new { all = true }));
        await MonitoringTestData.ExecuteAsync(fixture, "UPDATE radar.monitoring_schedules SET next_run_at = DATEADD(MINUTE, -5, SYSDATETIMEOFFSET()) WHERE id = @id", ("@id", due));

        var scheduler = MonitoringTestData.NewScheduler(fixture);
        await scheduler.RunOnceAsync(CancellationToken.None);
        await scheduler.RunOnceAsync(CancellationToken.None);

        Assert.Equal(1, await fixture.ScalarAsync<int>("SELECT COUNT(*) FROM radar.monitoring_runs WHERE tenant_id = @t AND schedule_id = @s AND schedule_name = N'Due'", ("@t", tenantId), ("@s", due)));
        Assert.Equal(0, await fixture.ScalarAsync<int>("SELECT COUNT(*) FROM radar.monitoring_runs WHERE schedule_id = @s", ("@s", later)));
        Assert.Equal(3, await fixture.ScalarAsync<int>("SELECT COUNT(*) FROM radar.screening_requests WHERE tenant_id = @t", ("@t", tenantId)));

        using var filtered = await client.SendAsync(Screenings.Get(a.Application, a.Tenant, $"/api/v1/monitoring/runs?scheduleId={due}"));
        var runs = (await filtered.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("content").EnumerateArray().ToList();
        Assert.Single(runs);
        Assert.Equal("Due", runs[0].GetProperty("scheduleName").GetString());
        using var none = await client.SendAsync(Screenings.Get(a.Application, a.Tenant, $"/api/v1/monitoring/runs?scheduleId={later}"));
        Assert.Empty((await none.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("content").EnumerateArray());
    }

    [Fact]
    public async Task overlapping_schedules_do_not_screen_a_supplier_twice_in_the_same_window()
    {
        var a = await fixture.SeedTenantAsync("sch-dedupe");
        using var client = fixture.Factory.CreateClient();
        await MonitoringTestData.CreateSuppliersAsync(client, a.Application, a.Tenant, 3);
        var tenantId = await MonitoringTestData.TenantIdAsync(fixture, a.Tenant);
        var first = await CreateAsync(client, a, Body("First"));
        var second = await CreateAsync(client, a, Body("Second"));
        await MonitoringTestData.ExecuteAsync(fixture, "UPDATE radar.monitoring_schedules SET next_run_at = DATEADD(MINUTE, -5, SYSDATETIMEOFFSET()) WHERE tenant_id = @t AND id IN (@a, @b)", ("@t", tenantId), ("@a", first), ("@b", second));
        var scheduler = MonitoringTestData.NewScheduler(fixture);

        await scheduler.RunOnceAsync(CancellationToken.None);
        await MonitoringTestData.CompletePendingAsync(fixture, tenantId, _ => []);
        for (var round = 0; round < 4; round++)
        {
            await scheduler.RunOnceAsync(CancellationToken.None);
        }

        Assert.Equal(2, await fixture.ScalarAsync<int>("SELECT COUNT(*) FROM radar.monitoring_runs WHERE tenant_id = @t AND schedule_id IS NOT NULL", ("@t", tenantId)));
        Assert.Equal(3, await fixture.ScalarAsync<int>("SELECT COUNT(*) FROM radar.screening_requests WHERE tenant_id = @t", ("@t", tenantId)));
    }

    [Fact]
    public async Task a_schedule_can_be_reviewed_now_without_moving_its_next_run()
    {
        var a = await fixture.SeedTenantAsync("sch-now");
        using var client = fixture.Factory.CreateClient();
        await MonitoringTestData.CreateSuppliersAsync(client, a.Application, a.Tenant, 2);
        var id = await CreateAsync(client, a, Body("Now"));
        var before = (await GetAsync(client, a, id)).GetProperty("nextRunAt").GetDateTimeOffset();

        using var run = await client.SendAsync(SupplierRequests.Json(HttpMethod.Post, a.Application, a.Tenant, $"{Schedules}/{id}/run", new { }));

        Assert.Equal(HttpStatusCode.Accepted, run.StatusCode);
        var view = await run.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(id, view.GetProperty("scheduleId").GetGuid());
        Assert.Equal(2, view.GetProperty("suppliersTotal").GetInt32());
        var after = await GetAsync(client, a, id);
        Assert.Equal(before, after.GetProperty("nextRunAt").GetDateTimeOffset());
        Assert.NotEqual(JsonValueKind.Null, after.GetProperty("lastRunAt").ValueKind);
    }

    private static object Body(string name, string frequency = "Daily", object? scope = null) => new
    {
        name,
        enabled = true,
        frequency,
        timeOfDay = "03:00",
        timeZone = "UTC",
        dayOfWeek = 1,
        dayOfMonth = 1,
        scope = scope ?? new { all = true },
    };

    private static async Task<Guid> CreateAsync(HttpClient client, (string Application, string Tenant) caller, object body)
    {
        using var response = await client.SendAsync(SupplierRequests.Json(HttpMethod.Post, caller.Application, caller.Tenant, Schedules, body));
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    private static async Task<JsonElement> GetAsync(HttpClient client, (string Application, string Tenant) caller, Guid id)
    {
        using var response = await client.SendAsync(Screenings.Get(caller.Application, caller.Tenant, $"{Schedules}/{id}"));
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task<List<JsonElement>> ListAsync(HttpClient client, (string Application, string Tenant) caller)
    {
        using var response = await client.SendAsync(Screenings.Get(caller.Application, caller.Tenant, Schedules));
        response.EnsureSuccessStatusCode();
        return [.. (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("content").EnumerateArray()];
    }

    private static async Task<int> PreviewAsync(HttpClient client, (string Application, string Tenant) caller, string query)
    {
        using var response = await client.SendAsync(Screenings.Get(caller.Application, caller.Tenant, $"{Schedules}/preview?{query}"));
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("suppliers").GetInt32();
    }
}
