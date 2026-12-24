using System.Net;
using Radar.IntegrationTests.Infrastructure;

namespace Radar.IntegrationTests.Monitoring;

/// <summary>The scheduler records every due window of a schedule: executed with its run, or missed when it was skipped (ADR 0010).</summary>
[Collection(RadarCollection.Name)]
public sealed class MonitoringWindowsTests(RadarFixture fixture)
{
    // Today at 03:00 UTC (the time of the schedule) minus the days.
    private const string DueDaysAgo = "UPDATE radar.monitoring_schedules SET next_run_at = DATEADD(HOUR, 3, DATEADD(DAY, -@days, CAST(CAST(SYSUTCDATETIME() AS DATE) AS DATETIMEOFFSET))) WHERE tenant_id = @t";

    [Fact]
    public async Task an_on_time_claim_records_one_executed_window_with_its_run()
    {
        var (_, tenantId) = await SeedAsync("win-ontime");
        await MonitoringTestData.ExecuteAsync(fixture, "UPDATE radar.monitoring_schedules SET next_run_at = DATEADD(MINUTE, -5, SYSDATETIMEOFFSET()) WHERE tenant_id = @t", ("@t", tenantId));

        await MonitoringTestData.NewScheduler(fixture).RunOnceAsync(CancellationToken.None);

        Assert.Equal(1, await Count(tenantId, ""));
        Assert.Equal(1, await Count(tenantId, "AND w.status = N'Executed' AND w.frequency = N'Daily' AND r.schedule_id = w.schedule_id AND r.scheduled_for = w.due_at AND r.started_at >= w.due_at"));
    }

    [Fact]
    public async Task a_late_claim_records_the_executed_window_and_the_ones_it_skipped()
    {
        var (_, tenantId) = await SeedAsync("win-late");
        await MonitoringTestData.ExecuteAsync(fixture, DueDaysAgo, ("@t", tenantId), ("@days", 4));

        await MonitoringTestData.NewScheduler(fixture).RunOnceAsync(CancellationToken.None);

        var next = await fixture.ScalarAsync<DateTimeOffset>("SELECT next_run_at FROM radar.monitoring_schedules WHERE tenant_id = @t", ("@t", tenantId));
        var due = await fixture.ScalarAsync<DateTimeOffset>("SELECT due_at FROM radar.monitoring_windows WHERE tenant_id = @t AND status = N'Executed'", ("@t", tenantId));
        var skipped = (int)(next - due).TotalDays - 1;
        Assert.True(skipped >= 3);
        Assert.Equal(skipped, await fixture.ScalarAsync<int>("SELECT COUNT(*) FROM radar.monitoring_windows WHERE tenant_id = @t AND status = N'Missed' AND monitoring_run_id IS NULL AND due_at > @due AND due_at < @next", ("@t", tenantId), ("@due", due), ("@next", next)));
        Assert.Equal(skipped + 1, await fixture.ScalarAsync<int>("SELECT COUNT(*) FROM radar.monitoring_windows WHERE tenant_id = @t", ("@t", tenantId)));
    }

    [Fact]
    public async Task a_claim_blocked_by_an_open_run_records_nothing_and_the_window_is_executed_later()
    {
        var (a, tenantId) = await SeedAsync("win-blocked");
        using var client = fixture.Factory.CreateClient();
        using var manual = await client.SendAsync(SupplierRequests.Json(HttpMethod.Post, a.Application, a.Tenant, "/api/v1/monitoring/runs", new { }));
        Assert.Equal(HttpStatusCode.Accepted, manual.StatusCode);
        await MonitoringTestData.ExecuteAsync(fixture, DueDaysAgo, ("@t", tenantId), ("@days", 2));

        await MonitoringTestData.NewScheduler(fixture).RunOnceAsync(CancellationToken.None);
        Assert.Equal(0, await fixture.ScalarAsync<int>("SELECT COUNT(*) FROM radar.monitoring_windows WHERE tenant_id = @t", ("@t", tenantId)));

        await MonitoringTestData.ExecuteAsync(fixture, "UPDATE radar.monitoring_runs SET status = N'Completed' WHERE tenant_id = @t", ("@t", tenantId));
        await MonitoringTestData.NewScheduler(fixture).RunOnceAsync(CancellationToken.None);

        Assert.Equal(1, await Count(tenantId, "AND w.status = N'Executed' AND r.started_at > w.due_at"));
    }

    [Fact]
    public async Task a_manual_run_records_no_window()
    {
        var (a, tenantId) = await SeedAsync("win-manual");
        using var client = fixture.Factory.CreateClient();

        using var manual = await client.SendAsync(SupplierRequests.Json(HttpMethod.Post, a.Application, a.Tenant, "/api/v1/monitoring/runs", new { }));

        Assert.Equal(HttpStatusCode.Accepted, manual.StatusCode);
        Assert.Equal(0, await fixture.ScalarAsync<int>("SELECT COUNT(*) FROM radar.monitoring_windows WHERE tenant_id = @t", ("@t", tenantId)));
    }

    [Fact]
    public async Task a_disabled_schedule_records_no_window()
    {
        var (_, tenantId) = await SeedAsync("win-disabled");
        await MonitoringTestData.ExecuteAsync(fixture, "UPDATE radar.monitoring_schedules SET is_enabled = 0, next_run_at = DATEADD(MINUTE, -5, SYSDATETIMEOFFSET()) WHERE tenant_id = @t", ("@t", tenantId));

        await MonitoringTestData.NewScheduler(fixture).RunOnceAsync(CancellationToken.None);

        Assert.Equal(0, await fixture.ScalarAsync<int>("SELECT COUNT(*) FROM radar.monitoring_windows WHERE tenant_id = @t", ("@t", tenantId)));
    }

    private async Task<((string Application, string Tenant) Caller, Guid TenantId)> SeedAsync(string tenant)
    {
        var a = await fixture.SeedTenantAsync(tenant);
        using var client = fixture.Factory.CreateClient();
        await MonitoringTestData.CreateSuppliersAsync(client, a.Application, a.Tenant, 1);
        await MonitoringTestData.EnableAsync(client, a.Application, a.Tenant, notifyOnlyOnChanges: false);
        return ((a.Application, a.Tenant), await MonitoringTestData.TenantIdAsync(fixture, a.Tenant));
    }

    private Task<int> Count(Guid tenantId, string condition) =>
        fixture.ScalarAsync<int>($"SELECT COUNT(*) FROM radar.monitoring_windows w LEFT JOIN radar.monitoring_runs r ON r.id = w.monitoring_run_id WHERE w.tenant_id = @t {condition}", ("@t", tenantId));
}
