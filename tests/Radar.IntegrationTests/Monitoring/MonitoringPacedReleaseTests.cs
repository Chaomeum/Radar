using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Radar.Api.Monitoring;
using Radar.IntegrationTests.Infrastructure;

namespace Radar.IntegrationTests.Monitoring;

/// <summary>
/// Runs with <c>Radar:Monitoring:PacedRelease</c> (ADR 0011, step 4): every supplier is registered, but a client has at most
/// <c>MaxOpenScreeningsPerTenant</c> monitoring screenings open and each round of the scheduler releases the next block.
/// </summary>
[Collection(RadarCollection.Name)]
public sealed class MonitoringPacedReleaseTests(RadarFixture fixture)
{
    private const int Quota = 10;
    private static readonly MonitoringOptions PacedOptions = new() { PacedRelease = true, MaxOpenScreeningsPerTenant = Quota };

    [Fact]
    public async Task a_paced_run_releases_the_quota_of_the_client_and_the_next_block_as_its_screenings_end()
    {
        await using var factory = Paced();
        using var client = factory.CreateClient();
        var a = await fixture.SeedTenantAsync("mon-paced");
        await MonitoringTestData.CreateSuppliersAsync(client, a.Application, a.Tenant, 25);
        var tenantId = await MonitoringTestData.TenantIdAsync(fixture, a.Tenant);
        var scheduler = MonitoringTestData.NewScheduler(factory.Services, PacedOptions);

        using var response = await client.SendAsync(SupplierRequests.Json(HttpMethod.Post, a.Application, a.Tenant, "/api/v1/monitoring/runs", new { }));

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        var run = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Running", run.GetProperty("status").GetString());
        Assert.Equal(25, run.GetProperty("suppliersTotal").GetInt32());
        Assert.Equal(25, await ChangesAsync(tenantId));
        Assert.Equal(Quota, await ScreeningsAsync(tenantId));

        var idle = await scheduler.RunOnceAsync(CancellationToken.None);
        Assert.Equal(0, idle.Released);
        Assert.Equal(Quota, await ScreeningsAsync(tenantId));

        await MonitoringTestData.CompletePendingAsync(fixture, tenantId, _ => []);
        var second = await scheduler.RunOnceAsync(CancellationToken.None);
        Assert.Equal(Quota, second.Released);
        Assert.Equal(20, await ScreeningsAsync(tenantId));
        Assert.Equal("Running", await StatusAsync(tenantId));

        await MonitoringTestData.CompletePendingAsync(fixture, tenantId, _ => []);
        await scheduler.RunOnceAsync(CancellationToken.None);
        Assert.Equal(25, await ScreeningsAsync(tenantId));
        Assert.Equal("Running", await StatusAsync(tenantId));

        await MonitoringTestData.CompletePendingAsync(fixture, tenantId, _ => []);
        var last = await scheduler.RunOnceAsync(CancellationToken.None);

        Assert.Equal(1, last.Completed);
        Assert.Equal("Completed", await StatusAsync(tenantId));
        Assert.Equal(25, await fixture.ScalarAsync<int>("SELECT suppliers_baseline FROM radar.monitoring_runs WHERE tenant_id = @t", ("@t", tenantId)));
        Assert.Equal(0, await fixture.ScalarAsync<int>("SELECT suppliers_failed FROM radar.monitoring_runs WHERE tenant_id = @t", ("@t", tenantId)));
    }

    [Fact]
    public async Task each_client_has_its_own_quota()
    {
        await using var factory = Paced();
        using var client = factory.CreateClient();
        var a = await fixture.SeedTenantAsync("mon-paced-a");
        var b = await fixture.SeedTenantAsync("mon-paced-b");
        await MonitoringTestData.CreateSuppliersAsync(client, a.Application, a.Tenant, 12);
        await MonitoringTestData.CreateSuppliersAsync(client, b.Application, b.Tenant, 12);
        var tenantA = await MonitoringTestData.TenantIdAsync(fixture, a.Tenant);
        var tenantB = await MonitoringTestData.TenantIdAsync(fixture, b.Tenant);

        using var runA = await client.SendAsync(SupplierRequests.Json(HttpMethod.Post, a.Application, a.Tenant, "/api/v1/monitoring/runs", new { }));
        using var runB = await client.SendAsync(SupplierRequests.Json(HttpMethod.Post, b.Application, b.Tenant, "/api/v1/monitoring/runs", new { }));

        Assert.Equal(HttpStatusCode.Accepted, runA.StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, runB.StatusCode);
        Assert.Equal(Quota, await ScreeningsAsync(tenantA));
        Assert.Equal(Quota, await ScreeningsAsync(tenantB));

        await MonitoringTestData.CompletePendingAsync(fixture, tenantA, _ => []);
        await MonitoringTestData.NewScheduler(factory.Services, PacedOptions).RunOnceAsync(CancellationToken.None);

        Assert.Equal(12, await ScreeningsAsync(tenantA));
        Assert.Equal(Quota, await ScreeningsAsync(tenantB));
    }

    [Fact]
    public async Task two_instances_release_the_next_block_once()
    {
        await using var factory = Paced();
        using var client = factory.CreateClient();
        var a = await fixture.SeedTenantAsync("mon-paced-two");
        await MonitoringTestData.CreateSuppliersAsync(client, a.Application, a.Tenant, 25);
        var tenantId = await MonitoringTestData.TenantIdAsync(fixture, a.Tenant);
        using var response = await client.SendAsync(SupplierRequests.Json(HttpMethod.Post, a.Application, a.Tenant, "/api/v1/monitoring/runs", new { }));
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        await MonitoringTestData.CompletePendingAsync(fixture, tenantId, _ => []);

        var schedulers = new[] { MonitoringTestData.NewScheduler(factory.Services, PacedOptions), MonitoringTestData.NewScheduler(factory.Services, PacedOptions) };
        await Task.WhenAll(schedulers.Select(scheduler => scheduler.RunOnceAsync(CancellationToken.None)));
        await Task.WhenAll(schedulers.Select(scheduler => scheduler.RunOnceAsync(CancellationToken.None)));

        Assert.Equal(2 * Quota, await ScreeningsAsync(tenantId));
        Assert.Equal(Quota, await OpenScreeningsAsync(tenantId));
        Assert.Equal(5, await fixture.ScalarAsync<int>("SELECT COUNT(*) FROM radar.supplier_changes WHERE tenant_id = @t AND screening_id IS NULL", ("@t", tenantId)));
    }

    [Fact]
    public async Task a_paced_run_is_closed_by_the_timeout_only_when_it_stops_progressing()
    {
        await using var factory = Paced();
        using var client = factory.CreateClient();
        var a = await fixture.SeedTenantAsync("mon-paced-timeout");
        await MonitoringTestData.CreateSuppliersAsync(client, a.Application, a.Tenant, 15);
        var tenantId = await MonitoringTestData.TenantIdAsync(fixture, a.Tenant);
        var scheduler = MonitoringTestData.NewScheduler(factory.Services, PacedOptions);
        using var response = await client.SendAsync(SupplierRequests.Json(HttpMethod.Post, a.Application, a.Tenant, "/api/v1/monitoring/runs", new { }));
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);

        // Started long ago, but its last block was released a moment ago: it is still progressing.
        await MonitoringTestData.ExecuteAsync(fixture, "UPDATE radar.monitoring_runs SET started_at = DATEADD(HOUR, -3, started_at) WHERE tenant_id = @t", ("@t", tenantId));
        await scheduler.RunOnceAsync(CancellationToken.None);
        Assert.Equal("Running", await StatusAsync(tenantId));

        // Nothing was released or ended for longer than the timeout.
        await MonitoringTestData.ExecuteAsync(fixture, "UPDATE radar.screening_requests SET requested_at = DATEADD(HOUR, -3, requested_at) WHERE tenant_id = @t", ("@t", tenantId));
        await scheduler.RunOnceAsync(CancellationToken.None);

        Assert.Equal("Completed", await StatusAsync(tenantId));
        Assert.Equal(15, await fixture.ScalarAsync<int>("SELECT suppliers_failed FROM radar.monitoring_runs WHERE tenant_id = @t", ("@t", tenantId)));
        Assert.Equal(Quota, await fixture.ScalarAsync<int>("SELECT COUNT(*) FROM radar.supplier_changes WHERE tenant_id = @t AND error_code = N'MONITORING_SCREENING_TIMEOUT'", ("@t", tenantId)));
        Assert.Equal(5, await fixture.ScalarAsync<int>("SELECT COUNT(*) FROM radar.supplier_changes WHERE tenant_id = @t AND error_code = N'SCREENING_NOT_CREATED'", ("@t", tenantId)));
    }

    [Fact]
    public async Task without_the_option_a_run_releases_every_supplier_at_once()
    {
        using var client = fixture.Factory.CreateClient();
        var a = await fixture.SeedTenantAsync("mon-paced-off");
        await MonitoringTestData.CreateSuppliersAsync(client, a.Application, a.Tenant, Quota + 2);
        var tenantId = await MonitoringTestData.TenantIdAsync(fixture, a.Tenant);

        using var response = await client.SendAsync(SupplierRequests.Json(HttpMethod.Post, a.Application, a.Tenant, "/api/v1/monitoring/runs", new { }));

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Equal(Quota + 2, await ScreeningsAsync(tenantId));
        Assert.Equal(0, await fixture.ScalarAsync<int>("SELECT COUNT(*) FROM radar.supplier_changes WHERE tenant_id = @t AND screening_id IS NULL", ("@t", tenantId)));
    }

    private WebApplicationFactory<Program> Paced() => fixture.Factory.WithWebHostBuilder(builder =>
    {
        builder.UseSetting("Radar:Monitoring:PacedRelease", "true");
        builder.UseSetting("Radar:Monitoring:MaxOpenScreeningsPerTenant", Quota.ToString(System.Globalization.CultureInfo.InvariantCulture));
        builder.UseSetting("Radar:Monitoring:Enabled", "false");
    });

    private Task<string> StatusAsync(Guid tenantId) =>
        fixture.ScalarAsync<string>("SELECT status FROM radar.monitoring_runs WHERE tenant_id = @t", ("@t", tenantId));

    private Task<int> ChangesAsync(Guid tenantId) =>
        fixture.ScalarAsync<int>("SELECT COUNT(*) FROM radar.supplier_changes WHERE tenant_id = @t", ("@t", tenantId));

    private Task<int> ScreeningsAsync(Guid tenantId) =>
        fixture.ScalarAsync<int>("SELECT COUNT(*) FROM radar.screening_requests WHERE tenant_id = @t", ("@t", tenantId));

    private Task<int> OpenScreeningsAsync(Guid tenantId) =>
        fixture.ScalarAsync<int>("SELECT COUNT(*) FROM radar.screening_requests WHERE tenant_id = @t AND status IN (N'Pending', N'Running')", ("@t", tenantId));
}
