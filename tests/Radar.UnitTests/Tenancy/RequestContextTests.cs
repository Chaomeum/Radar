using Radar.Api.Tenancy;

namespace Radar.UnitTests.Tenancy;

public sealed class RequestContextTests
{
    [Fact]
    public void outside_a_request_the_context_is_empty_and_the_required_values_throw()
    {
        var context = new RequestContext();

        Assert.Null(context.TenantId);
        Assert.False(context.CanManageTenants);
        Assert.Throws<InvalidOperationException>(() => context.RequiredApplicationId);
        Assert.Throws<InvalidOperationException>(() => context.RequiredTenantId);
        Assert.Throws<InvalidOperationException>(() => context.RequiredTenantCode);
    }

    [Fact]
    public void keeps_the_application_and_the_tenant_of_the_request()
    {
        var applicationId = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        var context = new RequestContext();

        context.SetApplication(applicationId, "ihub-ai", canManageTenants: true);
        context.SetTenant(tenantId, "demo-a");

        Assert.Equal(applicationId, context.RequiredApplicationId);
        Assert.Equal("ihub-ai", context.ApplicationCode);
        Assert.True(context.CanManageTenants);
        Assert.Equal(tenantId, context.RequiredTenantId);
        Assert.Equal("demo-a", context.RequiredTenantCode);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void rejects_blank_codes(string code)
    {
        var context = new RequestContext();

        Assert.Throws<ArgumentException>(() => context.SetApplication(Guid.NewGuid(), code, canManageTenants: false));
        Assert.Throws<ArgumentException>(() => context.SetTenant(Guid.NewGuid(), code));
    }
}
