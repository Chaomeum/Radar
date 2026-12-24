using FvIntegrityAi.Chassis.Errors;
using Radar.Api;
using Radar.Api.Tenancy;

namespace Radar.UnitTests.Tenancy;

public sealed class TenantRulesTests
{
    private static readonly TenantRef DemoA = new(Guid.Parse("7e000000-0000-4000-8000-000000000001"), "demo-a", IsActive: true);
    private static readonly TenantRef DemoB = new(Guid.Parse("7e000000-0000-4000-8000-000000000002"), "demo-b", IsActive: true);
    private static readonly TenantRef Inactive = new(Guid.Parse("7e000000-0000-4000-8000-0000000000ff"), "baja", IsActive: false);

    [Fact]
    public void acts_for_the_requested_tenant_when_the_application_is_linked_to_it()
    {
        Assert.Same(DemoB, TenantRules.Choose("demo-b", canManageTenants: false, DemoB, [DemoA, DemoB]));
    }

    [Fact]
    public void rejects_a_requested_tenant_the_application_is_not_linked_to()
    {
        var exception = Assert.Throws<DomainException>(() => TenantRules.Choose("demo-b", canManageTenants: false, DemoB, [DemoA]));

        Assert.Equal(RadarErrors.TenantNotAllowed, exception.Error);
    }

    [Fact]
    public void an_application_that_manages_tenants_acts_for_any_active_tenant()
    {
        Assert.Same(DemoB, TenantRules.Choose("demo-b", canManageTenants: true, DemoB, []));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void rejects_a_requested_tenant_that_does_not_exist_or_is_inactive(bool canManageTenants)
    {
        Assert.Equal(RadarErrors.TenantNotAllowed, Assert.Throws<DomainException>(() => TenantRules.Choose("nadie", canManageTenants, null, [DemoA])).Error);
        Assert.Equal(RadarErrors.TenantNotAllowed, Assert.Throws<DomainException>(() => TenantRules.Choose("baja", canManageTenants, Inactive, [Inactive])).Error);
    }

    [Fact]
    public void without_header_acts_for_the_only_active_linked_tenant()
    {
        Assert.Same(DemoA, TenantRules.Choose("  ", canManageTenants: false, null, [Inactive, DemoA]));
    }

    [Fact]
    public void without_header_asks_for_it_when_the_application_acts_for_several_tenants()
    {
        var exception = Assert.Throws<DomainException>(() => TenantRules.Choose(null, canManageTenants: false, null, [DemoA, DemoB]));

        Assert.Equal(RadarErrors.TenantRequired, exception.Error);
        Assert.Contains(TenantRules.TenantHeader, exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void without_header_and_without_links_only_a_manager_is_asked_for_the_header()
    {
        Assert.Equal(RadarErrors.TenantRequired, Assert.Throws<DomainException>(() => TenantRules.Choose(null, canManageTenants: true, null, [])).Error);
        Assert.Equal(RadarErrors.TenantNotAllowed, Assert.Throws<DomainException>(() => TenantRules.Choose(null, canManageTenants: false, null, [Inactive])).Error);
    }
}
