using FvIntegrityAi.Chassis.Errors;
using FvIntegrityAi.Chassis.Persistence;
using Microsoft.EntityFrameworkCore;
using Radar.Api.Email;
using Radar.Api.Infrastructure.Persistence;
using Radar.Api.Infrastructure.Security;

namespace Radar.Api.Admin;

/// <summary>Invitation and maintenance of the people who can sign in to the portal.</summary>
public sealed partial class UserAdministration(RadarDbContext db, UserEmailNotifier notifier, TimeProvider clock, ILogger<UserAdministration> logger)
{
    public async Task<IReadOnlyList<UserView>> ListAsync(CancellationToken cancellationToken)
    {
        var users = await db.PortalUsers.AsNoTracking().OrderBy(user => user.Email).ToListAsync(cancellationToken);
        var links = await LinksAsync(null, cancellationToken);
        return [.. users.Select(user => View(user, links.GetValueOrDefault(user.Id) ?? []))];
    }

    public async Task<UserView> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var user = await db.PortalUsers.AsNoTracking().SingleOrDefaultAsync(candidate => candidate.Id == id, cancellationToken)
            ?? throw new DomainException(RadarErrors.UserNotFound, "The user does not exist.");
        return View(user, (await LinksAsync(id, cancellationToken)).GetValueOrDefault(id) ?? []);
    }

    public async Task<UserView> CreateAsync(CreateUserRequest? request, CancellationToken cancellationToken)
    {
        if (request is null)
        {
            throw CommonExceptions.InvalidField("body", "Required: provide email, displayName and role.");
        }

        var email = Email(request.Email);
        var now = clock.GetUtcNow();
        var user = new PortalUser
        {
            Id = Guid.CreateVersion7(),
            Email = email,
            DisplayName = string.IsNullOrWhiteSpace(request.DisplayName) ? email : AdminRules.Name(request.DisplayName, "displayName"),
            Role = Role(request.Role),
            IsActive = true,
            CreatedAt = now,
            UpdatedAt = now,
        };
        db.PortalUsers.Add(user);
        var tenantIds = user.Role == PortalRoles.Client ? await ResolveTenantsAsync(request.Tenants, cancellationToken) : [];
        foreach (var tenantId in tenantIds)
        {
            db.PortalUserTenants.Add(new PortalUserTenant { UserId = user.Id, TenantId = tenantId, LinkedAt = now });
        }

        notifier.Stage(new UserInvited(user.Id, email, user.DisplayName, user.Role));
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (SqlErrors.IsUniqueViolation(exception))
        {
            throw new DomainException(RadarErrors.CodeConflict, $"A user with email '{email}' already exists.");
        }

        LogInvited(email, user.Role);
        return View(user, await CodesAsync(user.Id, cancellationToken));
    }

    public async Task<UserView> UpdateAsync(Guid id, UpdateUserRequest? request, Guid currentUserId, string? ifMatch, CancellationToken cancellationToken)
    {
        if (request is null)
        {
            throw CommonExceptions.InvalidField("body", "Required: provide what changes (displayName, role or isActive).");
        }

        var user = await db.PortalUsers.SingleOrDefaultAsync(candidate => candidate.Id == id, cancellationToken)
            ?? throw new DomainException(RadarErrors.UserNotFound, "The user does not exist.");
        var precondition = EntityTags.Check(ifMatch, user.RowVersion);
        var losesAccess = request.IsActive == false || (request.Role is not null && Role(request.Role) != PortalRoles.Admin);
        if (user.Id == currentUserId && losesAccess)
        {
            throw CommonExceptions.InvalidField("isActive", "You cannot remove your own administrator access.");
        }

        if (request.DisplayName is not null)
        {
            user.DisplayName = AdminRules.Name(request.DisplayName, "displayName");
        }

        if (request.Role is not null)
        {
            user.Role = Role(request.Role);
        }

        if (request.IsActive is { } isActive)
        {
            user.IsActive = isActive;
        }

        var now = clock.GetUtcNow();
        if (user.Role != PortalRoles.Client)
        {
            db.PortalUserTenants.RemoveRange(db.PortalUserTenants.Where(link => link.UserId == id));
        }
        else if (request.Tenants is not null || request.Role is not null)
        {
            var existing = await db.PortalUserTenants.Where(link => link.UserId == id).ToListAsync(cancellationToken);
            var wanted = request.Tenants is not null
                ? await ResolveTenantsAsync(request.Tenants, cancellationToken)
                : (existing.Count > 0 ? [.. existing.Select(link => link.TenantId)] : await ResolveTenantsAsync(null, cancellationToken));
            db.PortalUserTenants.RemoveRange(existing.Where(link => !wanted.Contains(link.TenantId)));
            foreach (var tenantId in wanted.Where(tenantId => existing.All(link => link.TenantId != tenantId)))
            {
                db.PortalUserTenants.Add(new PortalUserTenant { UserId = id, TenantId = tenantId, LinkedAt = now });
            }
        }

        user.UpdatedAt = now;
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw EntityTags.Stale(precondition);
        }

        LogUpdated(user.Email, user.IsActive);
        return View(user, await CodesAsync(id, cancellationToken));
    }

    private static UserView View(PortalUser user, IReadOnlyList<string> tenants) =>
        new(user.Id, user.Email, user.DisplayName, user.Role, user.IsActive, user.CreatedAt, user.LastLoginAt, tenants, EntityTags.Version(user.RowVersion));

    private async Task<IReadOnlyList<string>> CodesAsync(Guid id, CancellationToken cancellationToken) =>
        (await LinksAsync(id, cancellationToken)).GetValueOrDefault(id) ?? [];

    private async Task<Dictionary<Guid, IReadOnlyList<string>>> LinksAsync(Guid? userId, CancellationToken cancellationToken)
    {
        var rows = await (
                from link in db.PortalUserTenants.AsNoTracking()
                join tenant in db.Tenants.AsNoTracking() on link.TenantId equals tenant.Id
                where userId == null || link.UserId == userId
                orderby tenant.Code
                select new { link.UserId, tenant.Code })
            .ToListAsync(cancellationToken);
        return rows.GroupBy(row => row.UserId).ToDictionary(group => group.Key, group => (IReadOnlyList<string>)[.. group.Select(row => row.Code)]);
    }

    private async Task<List<Guid>> ResolveTenantsAsync(IReadOnlyList<string>? codes, CancellationToken cancellationToken)
    {
        var wanted = (codes ?? []).Select(code => code?.Trim() ?? string.Empty).Where(code => code.Length > 0).Distinct().ToList();
        if (wanted.Count == 0)
        {
            throw CommonExceptions.InvalidField("tenants", "A Client user needs at least one client (tenant code).");
        }

        var found = await db.Tenants.AsNoTracking().Where(tenant => wanted.Contains(tenant.Code)).Select(tenant => new { tenant.Id, tenant.Code }).ToListAsync(cancellationToken);
        var missing = wanted.Except(found.Select(tenant => tenant.Code)).FirstOrDefault();
        if (missing is not null)
        {
            throw CommonExceptions.InvalidField("tenants", $"Unknown client code '{missing}'.");
        }

        return [.. found.Select(tenant => tenant.Id)];
    }

    private static string Email(string? value)
    {
        var email = value?.Trim().ToLowerInvariant();
        if (email is null || email.Length > 320 || !System.Net.Mail.MailAddress.TryCreate(email, out var address) || address.Address != email)
        {
            throw CommonExceptions.InvalidField("email", "Must be a valid email.");
        }

        return email;
    }

    private static string Role(string? value)
    {
        var role = PortalRoles.IsValid(value) ? value! : null;
        return role ?? throw CommonExceptions.InvalidField("role", "Must be Admin, Operator or Client.");
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Invited user {Email} as {Role}")]
    private partial void LogInvited(string email, string role);

    [LoggerMessage(Level = LogLevel.Information, Message = "Updated user {Email} (active: {IsActive})")]
    private partial void LogUpdated(string email, bool isActive);
}
