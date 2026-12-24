using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Net.Http.Headers;
using Radar.Api.Infrastructure.Persistence;
using Radar.Api.Infrastructure.Security;
using Radar.Api.Tenancy;

namespace Radar.Api.Admin;

/// <summary>The caller's own identity; the portal uses it right after signing in.</summary>
[ApiController]
[ApiVersion(1.0)]
[Route("api/v{version:apiVersion}/me")]
[Produces("application/json")]
public sealed class MeController(RadarDbContext db, RequestContext context, TenantLogoStore logos) : ControllerBase
{
    /// <summary>Returns who you are and which roles you have.</summary>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <response code="403">Your account is not invited to Radar or is deactivated.</response>
    [HttpGet]
    [Authorize(Policy = RadarPolicies.ReadCatalog)]
    [ProducesResponseType<MeView>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    public async Task<MeView> GetAsync(CancellationToken cancellationToken)
    {
        var roles = RadarRoles.All.Where(role => RadarRoles.Has(User, role)).ToList();
        if (!Guid.TryParse(User.FindFirst(PortalRoles.PortalUserClaim)?.Value, out var id))
        {
            return new MeView(null, null, null, roles, []);
        }

        var user = await db.PortalUsers.AsNoTracking().SingleAsync(candidate => candidate.Id == id, cancellationToken);
        var tenants = await BoundTenantsAsync(id, cancellationToken);
        return new MeView(user.Email, user.DisplayName, user.Role, roles, [.. tenants.Select(tenant => tenant.Code)]);
    }

    /// <summary>Lists the active applications with their active tenants, to choose whom to work with in the portal.</summary>
    /// <param name="cancellationToken">Cancels the operation.</param>
    [HttpGet("projects")]
    [Authorize(Policy = RadarPolicies.ReadCatalog)]
    [ProducesResponseType<IReadOnlyList<ProjectView>>(StatusCodes.Status200OK)]
    public async Task<IReadOnlyList<ProjectView>> ProjectsAsync(CancellationToken cancellationToken)
    {
        var boundTo = await BoundTenantCodesAsync(cancellationToken);
        // An application without Tenants.Manage only sees itself; a person of EY (portal) or a Tenants.Manage caller sees all.
        var ownApplication = context.CanManageTenants || User.HasClaim(claim => claim.Type == PortalRoles.PortalUserClaim) ? null : context.ApplicationId;
        var rows = await (
                from application in db.Applications.AsNoTracking()
                where application.IsActive && (ownApplication == null || application.Id == ownApplication)
                join link in db.ApplicationTenants.AsNoTracking() on application.Id equals link.ApplicationId into links
                from link in links.DefaultIfEmpty()
                join tenant in db.Tenants.AsNoTracking() on link.TenantId equals tenant.Id into tenants
                from tenant in tenants.DefaultIfEmpty()
                orderby application.Code, tenant.Code
                select new { application.Code, application.Name, application.Color, TenantCode = tenant.Code, TenantName = tenant.Name, TenantActive = (bool?)tenant.IsActive })
            .ToListAsync(cancellationToken);
        var logoVersions = await db.TenantLogos.AsNoTracking()
            .Select(logo => new { logo.TenantCode, logo.ContentHash })
            .ToDictionaryAsync(logo => logo.TenantCode, logo => logo.ContentHash, StringComparer.OrdinalIgnoreCase, cancellationToken);
        return [.. rows.GroupBy(row => (row.Code, row.Name, row.Color))
            .Select(group => new ProjectView(
                group.Key.Code,
                group.Key.Name,
                [.. group.Where(row => row.TenantActive == true && (boundTo is null || boundTo.Contains(row.TenantCode)))
                    .Select(row => new ProjectTenantView(row.TenantCode, row.TenantName, logoVersions.GetValueOrDefault(row.TenantCode)))],
                group.Key.Color))
            .Where(project => boundTo is null || project.Tenants.Count > 0)];
    }

    /// <summary>Returns the logo of a client.</summary>
    /// <remarks>
    /// The portal links it with the <c>logoVersion</c> of <c>GET /api/v1/me/projects</c>; the <c>ETag</c> is that version, so
    /// <c>If-None-Match</c> answers 304 while it does not change. It does not use <c>X-Radar-Tenant</c>, so the client switcher
    /// can show several. A person of EY, or an application with <c>Tenants.Manage</c>, reads any client's logo; a Client user
    /// only the clients they are bound to; another application only the tenants linked to it.
    /// </remarks>
    /// <param name="code">Tenant code.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <response code="200">The image (PNG, JPEG or WebP).</response>
    /// <response code="304">The logo has not changed since the version in <c>If-None-Match</c>.</response>
    /// <response code="403">You cannot see that client.</response>
    /// <response code="404">The client has no logo.</response>
    [HttpGet("tenants/{code}/logo")]
    [Authorize(Policy = RadarPolicies.ReadCatalog)]
    [ProducesResponseType(typeof(Stream), StatusCodes.Status200OK, TenantLogoImage.Png, TenantLogoImage.Jpeg, TenantLogoImage.WebP)]
    [ProducesResponseType(StatusCodes.Status304NotModified)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> LogoAsync(string code, CancellationToken cancellationToken)
    {
        var logo = await logos.FindAsync(User, code, cancellationToken);
        Response.Headers.CacheControl = "private, no-cache";
        Response.Headers.XContentTypeOptions = "nosniff";
        return File(logo.Content, logo.ContentType, lastModified: null, new EntityTagHeaderValue($"\"{logo.ContentHash}\""));
    }

    // Null for EY staff (every client); the bound clients for a Client user. Applications are narrowed in ProjectsAsync.
    private async Task<HashSet<string>?> BoundTenantCodesAsync(CancellationToken cancellationToken)
    {
        if (!User.HasClaim(PortalRoles.PortalRoleClaim, PortalRoles.Client) || !Guid.TryParse(User.FindFirst(PortalRoles.PortalUserClaim)?.Value, out var id))
        {
            return null;
        }

        return [.. (await BoundTenantsAsync(id, cancellationToken)).Select(tenant => tenant.Code)];
    }

    private async Task<List<(string Code, string Name)>> BoundTenantsAsync(Guid userId, CancellationToken cancellationToken)
    {
        var rows = await (
                from link in db.PortalUserTenants.AsNoTracking()
                join tenant in db.Tenants.AsNoTracking() on link.TenantId equals tenant.Id
                where link.UserId == userId
                orderby tenant.Code
                select new { tenant.Code, tenant.Name })
            .ToListAsync(cancellationToken);
        return [.. rows.Select(row => (row.Code, row.Name))];
    }
}
