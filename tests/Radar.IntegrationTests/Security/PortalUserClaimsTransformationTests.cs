using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Radar.Api.Email;
using Radar.Api.Infrastructure.Persistence;
using Radar.Api.Infrastructure.Security;
using Radar.IntegrationTests.Support;

namespace Radar.IntegrationTests.Security;

/// <summary>Signs a person in with the claims of an Entra ID token (no <c>scp</c>) against a real SQL Server.</summary>
[Trait("Category", "Integration")]
public sealed class PortalUserClaimsTransformationTests(SqlServerFixture fixture) : IClassFixture<SqlServerFixture>
{
    private static UserEmailNotifier NotifierFor(RadarDbContext db, bool userNotifications = false) => new(
        db,
        Options.Create(new EmailOptions { Enabled = true, FromAddress = "radar@example.test", UserNotifications = userNotifications }),
        new ServiceCollection().AddSingleton<IEmailTemplate<UserFirstSignedIn>, UserFirstSignedInEmailTemplate>().BuildServiceProvider(),
        TimeProvider.System);

    private async Task<(PortalUser User, string ObjectId)> SeedInvitedAsync()
    {
        var user = new PortalUser
        {
            Id = Guid.CreateVersion7(),
            Email = $"first.{Guid.NewGuid():N}@example.com",
            DisplayName = "First Person",
            Role = PortalRoles.Operator,
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow,
        };
        await using var setup = fixture.NewContext();
        setup.PortalUsers.Add(user);
        await setup.SaveChangesAsync();
        return (user, Guid.NewGuid().ToString());
    }

    private async Task SignInAsync(PortalUser user, string objectId, bool userNotifications)
    {
        await using var db = fixture.NewContext();
        var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim("oid", objectId), new Claim("preferred_username", user.Email), new Claim("scp", "access_as_user")], "Bearer"));
        await new PortalUserClaimsTransformation(db, new ConfigurationBuilder().Build(), TimeProvider.System, NotifierFor(db, userNotifications)).TransformAsync(principal);
    }

    private async Task<int> FirstSignInEmailsAsync(Guid userId)
    {
        await using var db = fixture.NewContext();
        return await db.EmailDeliveries.IgnoreQueryFilters().CountAsync(delivery => delivery.UserId == userId && delivery.DedupKey == $"user-first-sign-in:{userId:N}");
    }

    [Fact]
    public async Task the_first_sign_in_of_an_invited_user_queues_one_email_and_later_ones_none()
    {
        var (user, objectId) = await SeedInvitedAsync();

        await SignInAsync(user, objectId, userNotifications: true);
        await SignInAsync(user, objectId, userNotifications: true);

        Assert.Equal(1, await FirstSignInEmailsAsync(user.Id));
    }

    [Fact]
    public async Task parallel_first_requests_of_the_same_user_queue_exactly_one_email()
    {
        var (user, objectId) = await SeedInvitedAsync();

        await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => SignInAsync(user, objectId, userNotifications: true)));

        Assert.Equal(1, await FirstSignInEmailsAsync(user.Id));
    }

    [Fact]
    public async Task the_first_sign_in_queues_nothing_while_the_switch_is_off()
    {
        var (user, objectId) = await SeedInvitedAsync();

        await SignInAsync(user, objectId, userNotifications: false);

        Assert.Equal(0, await FirstSignInEmailsAsync(user.Id));
        await using var check = fixture.NewContext();
        Assert.Equal(objectId, await check.PortalUsers.Where(candidate => candidate.Id == user.Id).Select(candidate => candidate.EntraObjectId).SingleAsync());
    }
    [Fact]
    public async Task TransformAsync_IdTokenOfBootstrapAdmin_GetsPortalUserAndAdminRoles()
    {
        await using var db = fixture.NewContext();
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Radar:Auth:BootstrapAdmins:0"] = "Admin.Person@example.com" })
            .Build();
        var transformation = new PortalUserClaimsTransformation(db, configuration, TimeProvider.System, NotifierFor(db));
        var principal = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim("oid", Guid.NewGuid().ToString()), new Claim("preferred_username", "admin.person@example.com"), new Claim("name", "Admin Person")],
            "Bearer"));

        var result = await transformation.TransformAsync(principal);

        Assert.True(result.HasClaim(claim => claim.Type == PortalRoles.PortalUserClaim));
        Assert.Equal(PortalRoles.RolesFor(PortalRoles.Admin).Order(), result.FindAll("roles").Select(claim => claim.Value).Order());
    }

    [Fact]
    public async Task TransformAsync_UserRowChangedByAParallelRequest_StillSignsIn()
    {
        var objectId = Guid.NewGuid().ToString();
        var user = new PortalUser
        {
            Id = Guid.CreateVersion7(),
            Email = $"{objectId}@example.com",
            DisplayName = "Parallel Person",
            EntraObjectId = objectId,
            Role = PortalRoles.Operator,
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow,
        };
        await using (var setup = fixture.NewContext())
        {
            setup.PortalUsers.Add(user);
            await setup.SaveChangesAsync();
        }

        // This request already holds the row when a parallel one updates it, so its row_version is stale.
        await using var db = fixture.NewContext();
        await db.PortalUsers.SingleAsync(candidate => candidate.Id == user.Id);
        await using (var parallel = fixture.NewContext())
        {
            await parallel.PortalUsers.Where(candidate => candidate.Id == user.Id)
                .ExecuteUpdateAsync(set => set.SetProperty(candidate => candidate.LastLoginAt, DateTimeOffset.UtcNow.AddHours(-1)));
        }

        var transformation = new PortalUserClaimsTransformation(db, new ConfigurationBuilder().Build(), TimeProvider.System, NotifierFor(db));
        var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim("oid", objectId), new Claim("scp", "access_as_user")], "Bearer"));

        var result = await transformation.TransformAsync(principal);

        Assert.True(result.HasClaim(PortalRoles.PortalUserClaim, user.Id.ToString()));
        await using var check = fixture.NewContext();
        var lastLogin = await check.PortalUsers.Where(candidate => candidate.Id == user.Id).Select(candidate => candidate.LastLoginAt).SingleAsync();
        Assert.True(lastLogin > DateTimeOffset.UtcNow.AddMinutes(-1));
    }

    [Theory]
    [InlineData("11111111-1111-1111-1111-111111111111", false)]
    [InlineData(null, false)]
    [InlineData("22222222-2222-2222-2222-222222222222", true)]
    public async Task TransformAsync_WithAConfiguredAuthority_OnlyLinksTokensOfThatTenant(string? tokenTenant, bool linked)
    {
        await using var db = fixture.NewContext();
        var email = $"tid.{Guid.NewGuid():N}@example.com";
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Jwt:Authority"] = "https://login.example.test/22222222-2222-2222-2222-222222222222/v2.0",
                ["Radar:Auth:BootstrapAdmins:0"] = email,
            })
            .Build();
        var claims = new List<Claim> { new("oid", Guid.NewGuid().ToString()), new("preferred_username", email) };
        if (tokenTenant is not null)
        {
            claims.Add(new Claim("tid", tokenTenant));
        }

        var result = await new PortalUserClaimsTransformation(db, configuration, TimeProvider.System, NotifierFor(db))
            .TransformAsync(new ClaimsPrincipal(new ClaimsIdentity(claims, "Bearer")));

        Assert.Equal(linked, result.HasClaim(claim => claim.Type == PortalRoles.PortalUserClaim));
        Assert.Equal(linked, result.HasClaim(claim => claim.Type == "roles"));
    }
}
