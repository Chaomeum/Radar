using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Radar.IntegrationTests.Infrastructure;

namespace Radar.IntegrationTests.Monitoring;

/// <summary>Periodic monitoring: scheduling across instances, change detection, notifications and isolation between clients.</summary>
[Collection(RadarCollection.Name)]
public sealed class MonitoringTests(RadarFixture fixture)
{
    [Theory]
    [InlineData(true, "COVERAGE_NOT_COMPARABLE")]
    [InlineData(false, "UNVERIFIED_CANDIDATE_MISSING")]
    public async Task a_missing_name_only_candidate_is_not_resolved_with_or_without_policy(bool legacy, string reason)
    {
        var a = await fixture.SeedTenantAsync(legacy ? "mon-policy" : "mon-name");
        using var client = fixture.Factory.CreateClient();
        await MonitoringTestData.CreateSuppliersAsync(client, a.Application, a.Tenant, 1);
        await MonitoringTestData.EnableAsync(client, a.Application, a.Tenant, notifyOnlyOnChanges: false);
        var tenantId = await MonitoringTestData.TenantIdAsync(fixture, a.Tenant);
        var scheduler = MonitoringTestData.NewScheduler(fixture);
        async Task RunAsync(string[] findings)
        {
            using var response = await client.SendAsync(SupplierRequests.Json(HttpMethod.Post, a.Application, a.Tenant, "/api/v1/monitoring/runs", new { }));
            Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
            await MonitoringTestData.CompletePendingAsync(fixture, tenantId, _ => findings);
            await scheduler.RunOnceAsync(CancellationToken.None);
        }

        await RunAsync(["Listed"]);
        var id = await fixture.ScalarAsync<Guid>("SELECT id FROM radar.screening_requests WHERE tenant_id = @t", ("@t", tenantId));
        using var results = await client.SendAsync(Screenings.Get(a.Application, a.Tenant, $"/api/v1/screenings/{id}/results"));
        Assert.Equal(HttpStatusCode.OK, results.StatusCode);
        var body = await results.Content.ReadFromJsonAsync<JsonElement>();
        var subject = Assert.Single(body.GetProperty("subjects").EnumerateArray());
        Assert.Equal("High", subject.GetProperty("riskLevel").GetString());
        var source = Assert.Single(subject.GetProperty("sources").EnumerateArray());
        Assert.Equal("OFAC", source.GetProperty("source").GetString());
        Assert.Equal("VerifyIdentity", source.GetProperty("reviewCode").GetString());
        var hit = Assert.Single(source.GetProperty("result").GetProperty("findings").EnumerateArray());
        Assert.Equal("NameOnly", hit.GetProperty("identityEvidence").GetString());
        if (legacy)
        {
            await MonitoringTestData.ExecuteAsync(fixture, "UPDATE radar.screening_requests SET policy_key = NULL WHERE tenant_id = @t", ("@t", tenantId));
        }

        await MonitoringTestData.ExecuteAsync(fixture, "UPDATE radar.monitoring_runs SET started_at = DATEADD(DAY, -1, started_at) WHERE tenant_id = @t", ("@t", tenantId));
        await RunAsync([]);
        Assert.Equal(1, await fixture.ScalarAsync<int>(
            """
            SELECT COUNT(*) FROM radar.supplier_changes WHERE tenant_id = @t AND previous_screening_id IS NOT NULL
                AND change_kind = N'Baseline' AND error_code = @reason AND resolved_count = 0
            """, ("@t", tenantId), ("@reason", reason)));
    }

    [Fact]
    public async Task two_schedulers_start_a_due_run_once()
    {
        var a = await fixture.SeedTenantAsync("mon-two");
        using var client = fixture.Factory.CreateClient();
        await MonitoringTestData.CreateSuppliersAsync(client, a.Application, a.Tenant, 3);
        await MonitoringTestData.EnableAsync(client, a.Application, a.Tenant, notifyOnlyOnChanges: false);
        var tenantId = await MonitoringTestData.TenantIdAsync(fixture, a.Tenant);
        await MonitoringTestData.ExecuteAsync(fixture, "UPDATE radar.monitoring_schedules SET next_run_at = DATEADD(MINUTE, -5, SYSDATETIMEOFFSET()) WHERE tenant_id = @t", ("@t", tenantId));

        var schedulers = new[] { MonitoringTestData.NewScheduler(fixture), MonitoringTestData.NewScheduler(fixture) };
        await Task.WhenAll(schedulers.Select(scheduler => scheduler.RunOnceAsync(CancellationToken.None)));
        await Task.WhenAll(schedulers.Select(scheduler => scheduler.RunOnceAsync(CancellationToken.None)));

        Assert.Equal(1, await fixture.ScalarAsync<int>("SELECT COUNT(*) FROM radar.monitoring_runs WHERE tenant_id = @t", ("@t", tenantId)));
        Assert.Equal(3, await fixture.ScalarAsync<int>("SELECT COUNT(*) FROM radar.screening_requests WHERE tenant_id = @t", ("@t", tenantId)));
        Assert.Equal(1, await fixture.ScalarAsync<int>("SELECT COUNT(*) FROM radar.monitoring_schedules WHERE tenant_id = @t AND next_run_at > SYSDATETIMEOFFSET()", ("@t", tenantId)));
    }

    [Fact]
    public async Task a_completed_run_classifies_the_suppliers_and_notifies_once()
    {
        var a = await fixture.SeedTenantAsync("mon-run");
        using var client = fixture.Factory.CreateClient();
        await MonitoringTestData.CreateSuppliersAsync(client, a.Application, a.Tenant, 3);
        await MonitoringTestData.EnableAsync(client, a.Application, a.Tenant, notifyOnlyOnChanges: false);
        var tenantId = await MonitoringTestData.TenantIdAsync(fixture, a.Tenant);
        await MonitoringTestData.ExecuteAsync(fixture, "UPDATE radar.applications SET webhook_url = N'https://example.test/hook', webhook_secret_ref = N'test' WHERE code = @c", ("@c", a.Application));
        var scheduler = MonitoringTestData.NewScheduler(fixture);

        using var first = await client.SendAsync(SupplierRequests.Json(HttpMethod.Post, a.Application, a.Tenant, "/api/v1/monitoring/runs", new { }));
        Assert.Equal(HttpStatusCode.Accepted, first.StatusCode);
        using var open = await client.SendAsync(SupplierRequests.Json(HttpMethod.Post, a.Application, a.Tenant, "/api/v1/monitoring/runs", new { }));
        Assert.Equal(HttpStatusCode.Conflict, open.StatusCode);

        await MonitoringTestData.CompletePendingAsync(fixture, tenantId, name => name.StartsWith("Supplier 1", StringComparison.Ordinal) ? [] : ["Listed"]);
        await scheduler.RunOnceAsync(CancellationToken.None);
        await scheduler.RunOnceAsync(CancellationToken.None);

        await MonitoringTestData.ExecuteAsync(fixture, "UPDATE radar.monitoring_runs SET started_at = DATEADD(DAY, -1, started_at) WHERE tenant_id = @t", ("@t", tenantId));
        using var second = await client.SendAsync(SupplierRequests.Json(HttpMethod.Post, a.Application, a.Tenant, "/api/v1/monitoring/runs", new { }));
        Assert.Equal(HttpStatusCode.Accepted, second.StatusCode);
        await MonitoringTestData.CompletePendingAsync(fixture, tenantId, name =>
            name.StartsWith("Supplier 0", StringComparison.Ordinal) ? ["Listed", "Another"] :
            name.StartsWith("Supplier 1", StringComparison.Ordinal) ? ["Listed"] : ["Listed"]);
        await scheduler.RunOnceAsync(CancellationToken.None);
        await scheduler.RunOnceAsync(CancellationToken.None);

        using var runs = await client.SendAsync(Screenings.Get(a.Application, a.Tenant, "/api/v1/monitoring/runs"));
        var content = (await runs.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("content").EnumerateArray().ToList();
        Assert.Equal(2, content.Count);
        var latest = content.Single(run => run.GetProperty("suppliersBaseline").GetInt32() == 0);
        Assert.Equal("Completed", latest.GetProperty("status").GetString());
        Assert.Equal(1, latest.GetProperty("suppliersNewFindings").GetInt32());
        Assert.Equal(1, latest.GetProperty("suppliersChanged").GetInt32());
        Assert.Equal(1, latest.GetProperty("suppliersUnchanged").GetInt32());
        var baseline = content.Single(run => run.GetProperty("suppliersBaseline").GetInt32() == 3);
        Assert.Equal("Completed", baseline.GetProperty("status").GetString());

        using var changes = await client.SendAsync(Screenings.Get(a.Application, a.Tenant, $"/api/v1/monitoring/runs/{latest.GetProperty("id").GetGuid()}/changes?kind=NewFindings"));
        var changed = (await changes.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("content").EnumerateArray().ToList();
        Assert.Single(changed);
        Assert.StartsWith("Supplier 1", changed[0].GetProperty("supplierName").GetString(), StringComparison.Ordinal);

        using var unread = await client.SendAsync(Screenings.Get(a.Application, a.Tenant, "/api/v1/notifications/unread-count"));
        Assert.Equal(2, (await unread.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("count").GetInt32());
        Assert.Equal(2, await fixture.ScalarAsync<int>("SELECT COUNT(*) FROM radar.webhook_deliveries WHERE tenant_id = @t AND event_type = N'monitoring.run.completed'", ("@t", tenantId)));
        Assert.Equal(2, await fixture.ScalarAsync<int>("SELECT COUNT(*) FROM radar.webhook_deliveries WHERE tenant_id = @t AND event_type = N'supplier.findings.changed'", ("@t", tenantId)));

        using var all = await client.SendAsync(SupplierRequests.Json(HttpMethod.Post, a.Application, a.Tenant, "/api/v1/notifications/read-all", new { }));
        Assert.Equal(HttpStatusCode.OK, all.StatusCode);
        using var after = await client.SendAsync(Screenings.Get(a.Application, a.Tenant, "/api/v1/notifications/unread-count"));
        Assert.Equal(0, (await after.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("count").GetInt32());
    }

    [Fact]
    public async Task a_run_without_changes_is_not_notified_when_only_changes_are_wanted()
    {
        var a = await fixture.SeedTenantAsync("mon-quiet");
        using var client = fixture.Factory.CreateClient();
        await MonitoringTestData.CreateSuppliersAsync(client, a.Application, a.Tenant, 1);
        await MonitoringTestData.EnableAsync(client, a.Application, a.Tenant, notifyOnlyOnChanges: true);
        var tenantId = await MonitoringTestData.TenantIdAsync(fixture, a.Tenant);
        var scheduler = MonitoringTestData.NewScheduler(fixture);

        for (var round = 0; round < 2; round++)
        {
            using var run = await client.SendAsync(SupplierRequests.Json(HttpMethod.Post, a.Application, a.Tenant, "/api/v1/monitoring/runs", new { }));
            Assert.Equal(HttpStatusCode.Accepted, run.StatusCode);
            await MonitoringTestData.CompletePendingAsync(fixture, tenantId, _ => ["Listed"]);
            await scheduler.RunOnceAsync(CancellationToken.None);
            await MonitoringTestData.ExecuteAsync(fixture, "UPDATE radar.monitoring_runs SET started_at = DATEADD(DAY, -1 - @n, started_at) WHERE tenant_id = @t", ("@t", tenantId), ("@n", round));
        }

        Assert.Equal(2, await fixture.ScalarAsync<int>("SELECT COUNT(*) FROM radar.monitoring_runs WHERE tenant_id = @t AND status = N'Completed'", ("@t", tenantId)));
        Assert.Equal(0, await fixture.ScalarAsync<int>("SELECT COUNT(*) FROM radar.notifications WHERE tenant_id = @t", ("@t", tenantId)));
    }

    [Fact]
    public async Task a_client_does_not_see_the_monitoring_of_another_client()
    {
        var a = await fixture.SeedTenantAsync("mon-iso-a");
        var b = await fixture.SeedTenantAsync("mon-iso-b");
        using var client = fixture.Factory.CreateClient();
        await MonitoringTestData.CreateSuppliersAsync(client, a.Application, a.Tenant, 1);
        await MonitoringTestData.EnableAsync(client, a.Application, a.Tenant, notifyOnlyOnChanges: false);
        using var run = await client.SendAsync(SupplierRequests.Json(HttpMethod.Post, a.Application, a.Tenant, "/api/v1/monitoring/runs", new { }));
        var runId = (await run.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        using var otherRun = await client.SendAsync(Screenings.Get(b.Application, b.Tenant, $"/api/v1/monitoring/runs/{runId}"));
        using var otherRuns = await client.SendAsync(Screenings.Get(b.Application, b.Tenant, "/api/v1/monitoring/runs"));
        using var otherSettings = await client.SendAsync(Screenings.Get(b.Application, b.Tenant, "/api/v1/monitoring/settings"));

        Assert.Equal(HttpStatusCode.NotFound, otherRun.StatusCode);
        Assert.Equal(0, (await otherRuns.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("content").GetArrayLength());
        Assert.False((await otherSettings.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("enabled").GetBoolean());
    }
}
