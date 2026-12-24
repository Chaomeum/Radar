using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Radar.Api.Monitoring;
using Radar.Api.Tenancy;
using Radar.IntegrationTests.Infrastructure;

namespace Radar.IntegrationTests.Monitoring;

/// <summary>The suppliers a monitoring run does not screen are recorded with the reason: already covered by another run, or over the limit.</summary>
[Collection(RadarCollection.Name)]
public sealed class MonitoringExclusionsTests(RadarFixture fixture)
{
    [Fact]
    public async Task the_suppliers_cut_by_the_limit_are_recorded_as_over_limit()
    {
        var (a, tenantId, runId) = await SeedAsync("exc-limit", 5, "Manual");

        await LaunchAsync(a, tenantId, runId, maxSuppliersPerRun: 3);

        Assert.Equal("Supplier 0:Pending,Supplier 1:Pending,Supplier 2:Pending", await ChangesAsync(runId));
        Assert.Equal("Supplier 3:OverLimit:null,Supplier 4:OverLimit:null", await ExclusionsAsync(runId));
        Assert.Equal(3, await fixture.ScalarAsync<int>("SELECT suppliers_total FROM radar.monitoring_runs WHERE id = @r", ("@r", runId)));
    }

    [Fact]
    public async Task a_scheduled_run_records_what_another_run_already_covered()
    {
        var (a, tenantId, first) = await SeedAsync("exc-covered", 5, "Manual");
        await LaunchAsync(a, tenantId, first, maxSuppliersPerRun: 3);
        var second = await InsertRunAsync(a, tenantId, "Scheduled");

        await LaunchAsync(a, tenantId, second, maxSuppliersPerRun: 1000);

        Assert.Equal("Supplier 3:Pending,Supplier 4:Pending", await ChangesAsync(second));
        Assert.Equal($"Supplier 0:Covered:{Upper(first)},Supplier 1:Covered:{Upper(first)},Supplier 2:Covered:{Upper(first)}", await ExclusionsAsync(second));
        Assert.Equal(2, await fixture.ScalarAsync<int>("SELECT suppliers_total FROM radar.monitoring_runs WHERE id = @r", ("@r", second)));
    }

    [Fact]
    public async Task a_scheduled_run_records_both_reasons_and_a_covered_supplier_is_never_over_limit()
    {
        var (a, tenantId, first) = await SeedAsync("exc-both", 6, "Manual");
        await LaunchAsync(a, tenantId, first, maxSuppliersPerRun: 2);
        var second = await InsertRunAsync(a, tenantId, "Scheduled");

        await LaunchAsync(a, tenantId, second, maxSuppliersPerRun: 2);

        Assert.Equal("Supplier 2:Pending,Supplier 3:Pending", await ChangesAsync(second));
        Assert.Equal($"Supplier 0:Covered:{Upper(first)},Supplier 1:Covered:{Upper(first)},Supplier 4:OverLimit:null,Supplier 5:OverLimit:null", await ExclusionsAsync(second));
    }

    [Fact]
    public async Task a_manual_run_ignores_the_dedupe_and_only_records_over_limit()
    {
        var (a, tenantId, first) = await SeedAsync("exc-manual", 5, "Manual");
        await LaunchAsync(a, tenantId, first, maxSuppliersPerRun: 3);
        var second = await InsertRunAsync(a, tenantId, "Manual");

        await LaunchAsync(a, tenantId, second, maxSuppliersPerRun: 2);

        Assert.Equal("Supplier 0:Pending,Supplier 1:Pending", await ChangesAsync(second));
        Assert.Equal("Supplier 2:OverLimit:null,Supplier 3:OverLimit:null,Supplier 4:OverLimit:null", await ExclusionsAsync(second));
    }

    [Fact]
    public async Task launching_a_run_again_does_not_duplicate_exclusions_nor_exclude_screened_suppliers()
    {
        var (a, tenantId, runId) = await SeedAsync("exc-retry", 5, "Manual");
        await LaunchAsync(a, tenantId, runId, maxSuppliersPerRun: 2);
        const string Excluded = "Supplier 2:OverLimit:null,Supplier 3:OverLimit:null,Supplier 4:OverLimit:null";
        Assert.Equal(Excluded, await ExclusionsAsync(runId));

        await ReopenAsync(runId);
        await LaunchAsync(a, tenantId, runId, maxSuppliersPerRun: 2);
        Assert.Equal(Excluded, await ExclusionsAsync(runId));

        await ReopenAsync(runId);
        await LaunchAsync(a, tenantId, runId, maxSuppliersPerRun: 4);
        Assert.Equal("Supplier 0:Pending,Supplier 1:Pending,Supplier 2:Pending,Supplier 3:Pending", await ChangesAsync(runId));
        Assert.Equal("Supplier 4:OverLimit:null", await ExclusionsAsync(runId));
    }

    private Task<int> ReopenAsync(Guid runId) =>
        MonitoringTestData.ExecuteAsync(fixture, "UPDATE radar.monitoring_runs SET status = N'Starting' WHERE id = @r", ("@r", runId));
    private async Task<(string Application, Guid TenantId, Guid RunId)> SeedAsync(string suffix, int suppliers, string trigger)
    {
        var a = await fixture.SeedTenantAsync(suffix);
        using var client = fixture.Factory.CreateClient();
        await MonitoringTestData.CreateSuppliersAsync(client, a.Application, a.Tenant, suppliers);
        var tenantId = await MonitoringTestData.TenantIdAsync(fixture, a.Tenant);
        return (a.Application, tenantId, await InsertRunAsync(a.Application, tenantId, trigger));
    }

    private async Task<Guid> InsertRunAsync(string application, Guid tenantId, string trigger)
    {
        var id = Guid.CreateVersion7();
        await MonitoringTestData.ExecuteAsync(
            fixture,
            """
            INSERT INTO radar.monitoring_runs (id, tenant_id, application_id, window_key, run_trigger, status, started_at)
            SELECT @id, @t, id, @key, @trigger, N'Starting', SYSDATETIMEOFFSET() FROM radar.applications WHERE code = @app
            """,
            ("@id", id), ("@t", tenantId), ("@key", $"test:{id:N}"), ("@trigger", trigger), ("@app", application));
        return id;
    }

    private async Task LaunchAsync(string application, Guid tenantId, Guid runId, int maxSuppliersPerRun)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var applicationId = await fixture.ScalarAsync<Guid>("SELECT id FROM radar.applications WHERE code = @c", ("@c", application));
        var tenant = await fixture.ScalarAsync<string>("SELECT code FROM radar.tenants WHERE id = @t", ("@t", tenantId));
        var context = services.GetRequiredService<RequestContext>();
        context.SetApplication(applicationId, application, canManageTenants: false);
        context.SetTenant(tenantId, tenant);
        var starter = ActivatorUtilities.CreateInstance<MonitoringRunStarter>(services, Options.Create(new MonitoringOptions { MaxSuppliersPerRun = maxSuppliersPerRun }));
        await starter.LaunchAsync(runId, CancellationToken.None);
    }

    private static string Upper(Guid id) => id.ToString().ToUpperInvariant();

    private Task<string> ChangesAsync(Guid runId) =>
        fixture.ScalarAsync<string>(
            """
            SELECT COALESCE(STRING_AGG(CONCAT(LEFT(s.name, 10), N':', c.change_kind), N',') WITHIN GROUP (ORDER BY s.normalized_name), N'')
            FROM radar.supplier_changes c JOIN radar.suppliers s ON s.id = c.supplier_id WHERE c.monitoring_run_id = @r
            """,
            ("@r", runId));

    private Task<string> ExclusionsAsync(Guid runId) =>
        fixture.ScalarAsync<string>(
            """
            SELECT COALESCE(STRING_AGG(CONCAT(LEFT(s.name, 10), N':', e.reason, N':', COALESCE(CONVERT(NVARCHAR(36), e.covered_by_run_id), N'null')), N',') WITHIN GROUP (ORDER BY s.normalized_name), N'')
            FROM radar.monitoring_run_exclusions e JOIN radar.suppliers s ON s.id = e.supplier_id WHERE e.monitoring_run_id = @r
            """,
            ("@r", runId));
}
