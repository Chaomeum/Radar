using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Radar.Api.Domain.Monitoring;
using Radar.Api.Monitoring;
using Radar.Api.Tenancy;
using Radar.IntegrationTests.Infrastructure;

namespace Radar.IntegrationTests.Monitoring;

/// <summary>Runs started by hand with <c>Radar:Monitoring:LaunchInBackground</c>: the request only claims the run and the scheduler launches it.</summary>
[Collection(RadarCollection.Name)]
public sealed class MonitoringBackgroundLaunchTests(RadarFixture fixture)
{
    private static readonly MonitoringOptions BackgroundOptions = new() { LaunchInBackground = true };

    [Fact]
    public async Task run_now_only_claims_the_run_and_the_next_round_launches_it()
    {
        await using var factory = Background(schedulerEnabled: false);
        using var client = factory.CreateClient();
        var a = await fixture.SeedTenantAsync("mon-bg-claim");
        await MonitoringTestData.CreateSuppliersAsync(client, a.Application, a.Tenant, 3);
        var tenantId = await MonitoringTestData.TenantIdAsync(fixture, a.Tenant);

        using var response = await client.SendAsync(SupplierRequests.Json(HttpMethod.Post, a.Application, a.Tenant, "/api/v1/monitoring/runs", new { }));

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        var run = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Starting", run.GetProperty("status").GetString());
        Assert.Equal(0, run.GetProperty("suppliersTotal").GetInt32());
        Assert.Equal(0, await ScreeningsAsync(tenantId));
        Assert.Equal(0, await fixture.ScalarAsync<int>("SELECT COUNT(*) FROM radar.supplier_changes WHERE tenant_id = @t", ("@t", tenantId)));

        await MonitoringTestData.NewScheduler(fixture, BackgroundOptions).RunOnceAsync(CancellationToken.None);

        Assert.Equal("Running", await StatusAsync(tenantId));
        Assert.Equal(3, await fixture.ScalarAsync<int>("SELECT suppliers_total FROM radar.monitoring_runs WHERE tenant_id = @t", ("@t", tenantId)));
        Assert.Equal(3, await ScreeningsAsync(tenantId));
    }

    [Fact]
    public async Task a_cancelled_request_does_not_leave_the_run_half_launched()
    {
        await using var factory = Background(schedulerEnabled: false);
        using var client = factory.CreateClient();
        var a = await fixture.SeedTenantAsync("mon-bg-cancel");
        await MonitoringTestData.CreateSuppliersAsync(client, a.Application, a.Tenant, 2);
        var tenantId = await MonitoringTestData.TenantIdAsync(fixture, a.Tenant);
        var applicationId = await fixture.ScalarAsync<Guid>("SELECT id FROM radar.applications WHERE code = @c", ("@c", a.Application));

        MonitoringRunView run;
        using (var request = new CancellationTokenSource())
        {
            await using var scope = factory.Services.CreateAsyncScope();
            var context = scope.ServiceProvider.GetRequiredService<RequestContext>();
            context.SetApplication(applicationId, a.Application, canManageTenants: false);
            context.SetTenant(tenantId, a.Tenant);
            run = await scope.ServiceProvider.GetRequiredService<MonitoringService>().RunNowAsync(null, request.Token);
            // The client goes away as soon as it has the answer.
            await request.CancelAsync();
        }

        Assert.Equal(MonitoringRunStatus.Starting, run.Status);

        await MonitoringTestData.NewScheduler(fixture, BackgroundOptions).RunOnceAsync(CancellationToken.None);

        Assert.Equal("Running", await StatusAsync(tenantId));
        Assert.Equal(2, await ScreeningsAsync(tenantId));
        Assert.Equal(0, await fixture.ScalarAsync<int>("SELECT COUNT(*) FROM radar.supplier_changes WHERE tenant_id = @t AND screening_id IS NULL", ("@t", tenantId)));
    }

    [Fact]
    public async Task run_now_wakes_the_scheduler_of_the_instance_without_waiting_for_the_next_round()
    {
        await using var factory = Background(schedulerEnabled: true);
        using var client = factory.CreateClient();
        var a = await fixture.SeedTenantAsync("mon-bg-wake");
        await MonitoringTestData.CreateSuppliersAsync(client, a.Application, a.Tenant, 2);
        var tenantId = await MonitoringTestData.TenantIdAsync(fixture, a.Tenant);

        using var response = await client.SendAsync(SupplierRequests.Json(HttpMethod.Post, a.Application, a.Tenant, "/api/v1/monitoring/runs", new { }));
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);

        // The rounds are an hour apart, so only the wake-up of run now can launch the run within the deadline.
        var deadline = DateTimeOffset.UtcNow.AddSeconds(30);
        while (await StatusAsync(tenantId) == "Starting" && DateTimeOffset.UtcNow < deadline)
        {
            await Task.Delay(200);
        }

        Assert.Equal("Running", await StatusAsync(tenantId));
        Assert.Equal(2, await ScreeningsAsync(tenantId));
    }

    [Fact]
    public async Task without_the_option_run_now_launches_the_run_in_the_request()
    {
        using var client = fixture.Factory.CreateClient();
        var a = await fixture.SeedTenantAsync("mon-bg-off");
        await MonitoringTestData.CreateSuppliersAsync(client, a.Application, a.Tenant, 2);
        var tenantId = await MonitoringTestData.TenantIdAsync(fixture, a.Tenant);

        using var response = await client.SendAsync(SupplierRequests.Json(HttpMethod.Post, a.Application, a.Tenant, "/api/v1/monitoring/runs", new { }));

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        var run = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Running", run.GetProperty("status").GetString());
        Assert.Equal(2, run.GetProperty("suppliersTotal").GetInt32());
        Assert.Equal(2, await ScreeningsAsync(tenantId));
    }

    private WebApplicationFactory<Program> Background(bool schedulerEnabled) => fixture.Factory.WithWebHostBuilder(builder =>
    {
        builder.UseSetting("Radar:Monitoring:LaunchInBackground", "true");
        builder.UseSetting("Radar:Monitoring:Enabled", schedulerEnabled ? "true" : "false");
        builder.UseSetting("Radar:Monitoring:IntervalSeconds", "3600");
    });

    private Task<string> StatusAsync(Guid tenantId) =>
        fixture.ScalarAsync<string>("SELECT status FROM radar.monitoring_runs WHERE tenant_id = @t", ("@t", tenantId));

    private Task<int> ScreeningsAsync(Guid tenantId) =>
        fixture.ScalarAsync<int>("SELECT COUNT(*) FROM radar.screening_requests WHERE tenant_id = @t", ("@t", tenantId));
}
