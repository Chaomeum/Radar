using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Radar.Api.Email;
using Radar.Api.Infrastructure.Persistence;
using Radar.Api.Infrastructure.Security;
using Radar.Api.Tenancy;

namespace Radar.UnitTests.Security;

public sealed class PortalUserClaimsTests
{
    private static UserEmailNotifier NotifierFor(RadarDbContext db) => new(db, Options.Create(new EmailOptions()), new ServiceCollection().BuildServiceProvider(), TimeProvider.System);

    [Fact]
    public void an_operator_can_screen_but_not_administer()
    {
        var roles = PortalRoles.RolesFor(PortalRoles.Operator);

        Assert.Contains(RadarRoles.ScreeningsCreate, roles);
        Assert.DoesNotContain(RadarRoles.TenantsManage, roles);
    }

    [Fact]
    public void an_admin_gets_every_role()
    {
        Assert.Equal(RadarRoles.All, PortalRoles.RolesFor(PortalRoles.Admin));
    }

    [Theory]
    [InlineData("Admin", true)]
    [InlineData("Operator", true)]
    [InlineData("Root", false)]
    [InlineData(null, false)]
    public void only_known_roles_are_valid(string? role, bool expected) => Assert.Equal(expected, PortalRoles.IsValid(role));

    [Fact]
    public async Task a_token_of_an_application_is_left_untouched()
    {
        var options = new DbContextOptionsBuilder<RadarDbContext>()
            .UseSqlServer("Server=localhost;Database=radar;Integrated Security=true;TrustServerCertificate=true")
            .Options;
        await using var db = new RadarDbContext(options, new RequestContext());
        var transformation = new PortalUserClaimsTransformation(db, new ConfigurationBuilder().Build(), TimeProvider.System, NotifierFor(db));
        var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim("azp", "app"), new Claim("roles", "Screenings.Read")], "test"));

        var result = await transformation.TransformAsync(principal);

        Assert.Same(principal, result);
        Assert.Single(result.Identities);
    }

    [Fact]
    public async Task an_application_token_with_an_object_id_but_no_scp_or_email_is_left_untouched()
    {
        var options = new DbContextOptionsBuilder<RadarDbContext>()
            .UseSqlServer("Server=localhost;Database=radar;Integrated Security=true;TrustServerCertificate=true")
            .Options;
        await using var db = new RadarDbContext(options, new RequestContext());
        var transformation = new PortalUserClaimsTransformation(db, new ConfigurationBuilder().Build(), TimeProvider.System, NotifierFor(db));
        var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim("oid", Guid.NewGuid().ToString()), new Claim("azp", "app")], "test"));

        var result = await transformation.TransformAsync(principal);

        Assert.Same(principal, result);
        Assert.Single(result.Identities);
    }
}
