using Microsoft.EntityFrameworkCore;
using Radar.Api.Infrastructure.Persistence;
using Radar.Api.Tenancy;

namespace Radar.UnitTests.Tenancy;

public sealed class TenantIsolationTests
{
    private static readonly Guid DemoA = Guid.Parse("7e000000-0000-4000-8000-000000000001");
    private static readonly Guid DemoB = Guid.Parse("7e000000-0000-4000-8000-000000000002");

    [Fact]
    public void every_table_with_rows_of_a_tenant_is_filtered_by_it_except_the_links_to_the_tenant_and_the_outbox()
    {
        using var context = ContextFor(DemoA);
        var withTenant = context.Model.GetEntityTypes().Where(entity => entity.FindProperty("TenantId") is not null).ToList();

        var filtered = withTenant.Where(entity => entity.GetDeclaredQueryFilters().Count > 0).Select(entity => entity.ClrType.Name).Order(StringComparer.Ordinal);
        var unfiltered = withTenant.Where(entity => entity.GetDeclaredQueryFilters().Count == 0).Select(entity => entity.ClrType.Name).Order(StringComparer.Ordinal);

        Assert.Equal(["EmailDelivery", "Evidence", "Finding", "MonitoringPlan", "MonitoringRun", "MonitoringRunExclusion", "MonitoringSettings", "MonitoringWindowRecord", "PortalNotification", "ScreeningRequest", "ScreeningSubject", "SourceResult", "SourceSearch", "SourceSearchCall", "Subject", "Supplier", "SupplierChange", "SupplierImport", "SupplierImportError", "WebhookDelivery"], filtered);

        // The outbox relay runs without a tenant and must see every pending message; the tenant only orders the dispatch (ADR 0011).
        Assert.Equal(["ApplicationTenant", "OutboxMessage", "PortalUserTenant", "TenantSource"], unfiltered);
    }

    [Fact]
    public void the_queries_of_a_request_only_read_the_rows_of_its_tenant()
    {
        using var contextA = ContextFor(DemoA);
        using var contextB = ContextFor(DemoB);

        var sqlA = contextA.Findings.ToQueryString();
        var sqlB = contextB.Findings.ToQueryString();

        Assert.Contains("[tenant_id] =", sqlA, StringComparison.Ordinal);
        Assert.Contains(DemoA.ToString(), sqlA, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(DemoB.ToString(), sqlA, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(DemoB.ToString(), sqlB, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void outside_a_tenant_request_the_filter_reads_no_tenant()
    {
        using var context = ContextFor(null);

        Assert.Contains(Guid.Empty.ToString(), context.ScreeningRequests.ToQueryString(), StringComparison.Ordinal);
    }

    private static RadarDbContext ContextFor(Guid? tenantId)
    {
        var requestContext = new RequestContext();
        if (tenantId is { } id)
        {
            requestContext.SetTenant(id, "demo");
        }

        // No connection is opened: the model and the SQL are built in memory.
        var options = new DbContextOptionsBuilder<RadarDbContext>()
            .UseSqlServer("Server=localhost;Database=radar;Integrated Security=true;TrustServerCertificate=true")
            .Options;
        return new RadarDbContext(options, requestContext);
    }
}
