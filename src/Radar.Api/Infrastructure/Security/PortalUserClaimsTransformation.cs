using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using Radar.Api.Email;
using Radar.Api.Infrastructure.Persistence;

namespace Radar.Api.Infrastructure.Security;

/// <summary>
/// Turns an Entra token of a person (an access token with <c>scp</c>, or the ID token the portal sends while the app
/// registration exposes no scope) into the Radar roles of its user. The token must come from the Entra tenant of <c>Jwt:Authority</c> (<c>tid</c>), when that names one. The user is found by
/// <c>oid</c>, or by email the first time (invitation) and then linked to the <c>oid</c>. Without an active user the token
/// gets no roles and every endpoint answers 403. The emails of <c>Radar:Auth:BootstrapAdmins</c> are created as Admin on
/// their first sign-in, so there is always someone who can invite the rest.
/// </summary>
public sealed class PortalUserClaimsTransformation(RadarDbContext db, IConfiguration configuration, TimeProvider clock, UserEmailNotifier notifier) : IClaimsTransformation
{
    private static readonly string[] EmailClaims = ["email", "preferred_username", "upn", ClaimTypes.Email, ClaimTypes.Upn];
    private static readonly string[] ObjectIdClaims = ["oid", "http://schemas.microsoft.com/identity/claims/objectidentifier"];
    private static readonly TimeSpan LastLoginRefresh = TimeSpan.FromMinutes(5);

    public async Task<ClaimsPrincipal> TransformAsync(ClaimsPrincipal principal)
    {
        ArgumentNullException.ThrowIfNull(principal);
        if (principal.Identity?.IsAuthenticated != true
            || principal.HasClaim(claim => claim.Type == PortalRoles.PortalUserClaim))
        {
            return principal;
        }

        var objectId = ObjectIdClaims.Select(type => principal.FindFirst(type)?.Value).FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));
        var email = EmailClaims.Select(type => principal.FindFirst(type)?.Value).FirstOrDefault(value => !string.IsNullOrWhiteSpace(value))?.Trim().ToLowerInvariant();
        // A person brings scp (access token) or, with the ID token the portal sends while the app registration exposes no
        // scope, an email/UPN; application tokens (client credentials) carry neither.
        if (objectId is null || (principal.FindFirst("scp") is null && email is null))
        {
            return principal;
        }

        if (!IsFromExpectedTenant(principal))
        {
            return principal;
        }

        var user = await db.PortalUsers.SingleOrDefaultAsync(candidate => candidate.EntraObjectId == objectId);
        if (user is null && email is not null)
        {
            user = await db.PortalUsers.SingleOrDefaultAsync(candidate => candidate.Email == email && candidate.EntraObjectId == null);
            user ??= IsBootstrapAdmin(email) ? NewBootstrapAdmin(email, principal) : null;
        }

        if (user is null || !user.IsActive)
        {
            return principal;
        }

        await RecordSignInAsync(user, objectId);

        var identity = new ClaimsIdentity();
        identity.AddClaim(new Claim(PortalRoles.PortalUserClaim, user.Id.ToString()));
        identity.AddClaim(new Claim(PortalRoles.PortalRoleClaim, user.Role));
        foreach (var role in PortalRoles.RolesFor(user.Role))
        {
            identity.AddClaim(new Claim("roles", role));
        }

        principal.AddIdentity(identity);
        return principal;
    }

    // Runs on every request, and a page fires several in parallel: a tracked update would trip the row_version
    // concurrency token (500) and change the user's ETag on every call, so it is a conditional set-based update instead.
    private async Task RecordSignInAsync(PortalUser user, string objectId)
    {
        var now = clock.GetUtcNow();
        if (db.Entry(user).State == EntityState.Added)
        {
            user.EntraObjectId = objectId;
            user.LastLoginAt = now;
            await db.SaveChangesAsync();
            return;
        }

        if (user.EntraObjectId is null)
        {
            await LinkAsync(user, objectId, now);
            return;
        }

        var stale = now - LastLoginRefresh;
        await db.PortalUsers
            .Where(candidate => candidate.Id == user.Id && (candidate.LastLoginAt == null || candidate.LastLoginAt < stale))
            .ExecuteUpdateAsync(set => set.SetProperty(candidate => candidate.LastLoginAt, now));
    }

    // Only the request whose update links the account (one row) stages the first sign-in email, in the same transaction as the link.
    private async Task LinkAsync(PortalUser user, string objectId, DateTimeOffset now) =>
        await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            db.ChangeTracker.Clear();
            await using var transaction = await db.Database.BeginTransactionAsync();
            var linked = await db.PortalUsers
                .Where(candidate => candidate.Id == user.Id && candidate.EntraObjectId == null)
                .ExecuteUpdateAsync(set => set.SetProperty(candidate => candidate.EntraObjectId, objectId).SetProperty(candidate => candidate.LastLoginAt, now));
            if (linked == 1 && notifier.Stage(new UserFirstSignedIn(user.Id, user.Email, user.DisplayName, user.Role, now)))
            {
                await db.SaveChangesAsync();
            }

            await transaction.CommitAsync();
        });
    // The tenant is the one of Jwt:Authority; without a tenant GUID there (development) nothing is checked. Otherwise a token
    // from another Entra tenant with a matching email must not take over an invited user (SEC-008).
    private bool IsFromExpectedTenant(ClaimsPrincipal principal)
    {
        var expected = (configuration["Jwt:Authority"] ?? string.Empty)
            .Split('/', StringSplitOptions.RemoveEmptyEntries)
            .FirstOrDefault(segment => Guid.TryParse(segment, out _));
        return expected is null
            || string.Equals(principal.FindFirst("tid")?.Value ?? principal.FindFirst("http://schemas.microsoft.com/identity/claims/tenantid")?.Value, expected, StringComparison.OrdinalIgnoreCase);
    }

    private bool IsBootstrapAdmin(string email) =>
        (configuration.GetSection("Radar:Auth:BootstrapAdmins").Get<string[]>() ?? [])
            .Any(candidate => string.Equals(candidate.Trim(), email, StringComparison.OrdinalIgnoreCase));

    private PortalUser NewBootstrapAdmin(string email, ClaimsPrincipal principal)
    {
        var now = clock.GetUtcNow();
        var user = new PortalUser
        {
            Id = Guid.CreateVersion7(),
            Email = email,
            DisplayName = principal.FindFirst("name")?.Value ?? email,
            Role = PortalRoles.Admin,
            IsActive = true,
            CreatedAt = now,
            UpdatedAt = now,
        };
        db.PortalUsers.Add(user);
        return user;
    }
}
