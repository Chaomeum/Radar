using System.Security.Claims;
using FvIntegrityAi.Chassis.Errors;
using Microsoft.EntityFrameworkCore;
using Radar.Api.Infrastructure.Persistence;
using Radar.Api.Infrastructure.Security;
using Radar.Api.Tenancy;

namespace Radar.Api.Admin;

/// <summary>The client logos: EY uploads and removes them; the portal reads the ones of the clients the caller may see.</summary>
public sealed partial class TenantLogoStore(RadarDbContext db, RequestContext context, TimeProvider clock, ILogger<TenantLogoStore> logger)
{
    /// <summary>Stores (or replaces) the logo of a tenant.</summary>
    /// <param name="code">Tenant code.</param>
    /// <param name="content">The image.</param>
    /// <param name="declaredContentType">The type the uploader declared; it must agree with the content.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The code as stored and the new version of the logo.</returns>
    public async Task<string> SaveAsync(string code, byte[] content, string? declaredContentType, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        var tenantCode = await TenantCodeAsync(code, cancellationToken);
        var contentType = TenantLogoImage.ContentType(content, declaredContentType);
        var version = TenantLogoImage.Version(content);
        var logo = await db.TenantLogos.SingleOrDefaultAsync(candidate => candidate.TenantCode == tenantCode, cancellationToken);
        if (logo is null)
        {
            logo = new TenantLogo { TenantCode = tenantCode, Content = content, ContentType = contentType, ContentHash = version };
            db.TenantLogos.Add(logo);
        }

        logo.Content = content;
        logo.ContentType = contentType;
        logo.ContentHash = version;
        logo.UpdatedAt = clock.GetUtcNow();
        logo.UpdatedBy = context.ActorOrApplication is { Length: > 320 } actor ? actor[..320] : context.ActorOrApplication;
        await db.SaveChangesAsync(cancellationToken);
        LogSaved(tenantCode, contentType, content.Length);
        return tenantCode;
    }

    /// <summary>Removes the logo of a tenant; nothing happens when it has none.</summary>
    /// <param name="code">Tenant code.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    public async Task DeleteAsync(string code, CancellationToken cancellationToken)
    {
        var tenantCode = await TenantCodeAsync(code, cancellationToken);
        var removed = await db.TenantLogos.Where(logo => logo.TenantCode == tenantCode).ExecuteDeleteAsync(cancellationToken);
        if (removed > 0)
        {
            LogDeleted(tenantCode);
        }
    }

    /// <summary>
    /// The logo of a tenant the caller may see: an EY person, or a <c>Tenants.Manage</c> application, any tenant; a Client user
    /// only the tenants they are bound to; another application only the tenants linked to it.
    /// </summary>
    /// <param name="user">The caller.</param>
    /// <param name="code">Tenant code.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The logo.</returns>
    /// <exception cref="DomainException">The caller may not see that tenant (<c>TENANT_NOT_ALLOWED</c>), or it has no logo (<c>TENANT_LOGO_NOT_FOUND</c>).</exception>
    public async Task<TenantLogo> FindAsync(ClaimsPrincipal user, string code, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        var wanted = code?.Trim() ?? string.Empty;
        // Authorisation first: whoever may not see a tenant cannot tell whether it exists or has a logo.
        if (!await MaySeeAsync(user, wanted, cancellationToken))
        {
            throw new DomainException(RadarErrors.TenantNotAllowed, $"You cannot see tenant '{wanted}'.");
        }

        return await db.TenantLogos.AsNoTracking().SingleOrDefaultAsync(logo => logo.TenantCode == wanted, cancellationToken)
            ?? throw new DomainException(RadarErrors.TenantLogoNotFound, $"Tenant '{wanted}' has no logo.");
    }

    private async Task<bool> MaySeeAsync(ClaimsPrincipal user, string code, CancellationToken cancellationToken)
    {
        var portalUser = user.FindFirst(PortalRoles.PortalUserClaim)?.Value;
        if (user.HasClaim(PortalRoles.PortalRoleClaim, PortalRoles.Client))
        {
            return Guid.TryParse(portalUser, out var userId) && await (
                    from link in db.PortalUserTenants.AsNoTracking()
                    join tenant in db.Tenants.AsNoTracking() on link.TenantId equals tenant.Id
                    where link.UserId == userId && tenant.Code == code
                    select link)
                .AnyAsync(cancellationToken);
        }

        if (portalUser is not null || context.CanManageTenants)
        {
            return true;
        }

        return context.ApplicationId is { } applicationId && await (
                from link in db.ApplicationTenants.AsNoTracking()
                join tenant in db.Tenants.AsNoTracking() on link.TenantId equals tenant.Id
                where link.ApplicationId == applicationId && tenant.Code == code
                select link)
            .AnyAsync(cancellationToken);
    }

    private async Task<string> TenantCodeAsync(string code, CancellationToken cancellationToken)
    {
        var wanted = code?.Trim() ?? string.Empty;
        return await db.Tenants.AsNoTracking().Where(tenant => tenant.Code == wanted).Select(tenant => tenant.Code).SingleOrDefaultAsync(cancellationToken)
            ?? throw new DomainException(RadarErrors.TenantNotFound, $"Tenant '{wanted}' does not exist.");
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Stored the logo of tenant {TenantCode} ({ContentType}, {Length} bytes)")]
    private partial void LogSaved(string tenantCode, string contentType, int length);

    [LoggerMessage(Level = LogLevel.Information, Message = "Removed the logo of tenant {TenantCode}")]
    private partial void LogDeleted(string tenantCode);
}
