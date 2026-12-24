using System.Diagnostics;
using System.Security.Claims;
using FvIntegrityAi.Chassis.Errors;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;
using Radar.Api.Infrastructure.Persistence;
using Radar.Api.Infrastructure.Security;

namespace Radar.Api.Tenancy;

/// <summary>
/// Resolves, once per request and before the action, the application that calls (from <c>azp</c>/<c>appid</c>, or
/// <c>X-Radar-Application</c> in development) and, on <see cref="TenantScopedAttribute"/> endpoints, the tenant it acts for.
/// Later the portal will resolve the tenant from its user here too.
/// </summary>
public sealed partial class RequestContextFilter(RadarDbContext db, RequestContext requestContext, ILogger<RequestContextFilter> logger) : IAsyncResourceFilter
{
    private static readonly string[] EntraApplicationClaims = ["azp", "appid"];
    private static readonly string[] ActorClaims = ["email", "preferred_username", "upn", ClaimTypes.Email, ClaimTypes.Upn];

    public async Task OnResourceExecutionAsync(ResourceExecutingContext context, ResourceExecutionDelegate next)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(next);

        var http = context.HttpContext;
        if (http.User.Identity?.IsAuthenticated != true)
        {
            await next();
            return;
        }

        // Deny by default: an API key reaches only the actions that opt in with [ApiKeyAccess] (ADR 0013).
        if (ApiKeyClaims.IsApiKey(http.User) && !context.ActionDescriptor.EndpointMetadata.Any(metadata => metadata is ApiKeyAccessAttribute))
        {
            throw new DomainException(RadarErrors.ApiKeyNotAllowed, "This endpoint cannot be called with an API key.");
        }

        var cancellationToken = http.RequestAborted;
        requestContext.SetActor(ActorClaims.Select(type => http.User.FindFirst(type)?.Value).FirstOrDefault(value => !string.IsNullOrWhiteSpace(value)));
        var isPortalUser = http.User.HasClaim(claim => claim.Type == PortalRoles.PortalUserClaim);
        var tenantScoped = context.ActionDescriptor.EndpointMetadata.Any(metadata => metadata is TenantScopedAttribute);
        if (isPortalUser && http.Request.Headers[DevelopmentAuthenticationHandler.ApplicationHeader].ToString().Trim().Length == 0 && !tenantScoped)
        {
            await next();
            return;
        }

        var isClient = http.User.HasClaim(PortalRoles.PortalRoleClaim, PortalRoles.Client);
        if (isClient)
        {
            await ResolveClientAsync(http, tenantScoped, cancellationToken);
            await RunAsync(next);
            return;
        }

        var application = await FindApplicationAsync(http.User, http.Request, isPortalUser, cancellationToken);
        if (application is null || !application.IsActive)
        {
            throw new DomainException(RadarErrors.ApplicationNotRegistered, isPortalUser
                ? "Provide the application with the X-Radar-Application header."
                : "The calling application is not registered in Radar or is not active.");
        }

        // Whoever signs in to the portal is from EY: they can act for any tenant of the application they choose.
        requestContext.SetApplication(application.Id, application.Code, isPortalUser || RadarRoles.Has(http.User, RadarRoles.TenantsManage));
        if (http.User.FindFirst(ApiKeyClaims.KeyIdClaim)?.Value is { Length: > 0 } apiKeyId && ApiKeyClaims.IsApiKey(http.User))
        {
            requestContext.SetApiKey(apiKeyId);
        }

        if (tenantScoped)
        {
            var requestedCode = http.Request.Headers[TenantRules.TenantHeader].ToString().Trim();
            TenantRef? requested = null;
            if (requestedCode.Length > 0)
            {
                requested = await db.Tenants.AsNoTracking()
                    .Where(tenant => tenant.Code == requestedCode)
                    .Select(tenant => new TenantRef(tenant.Id, tenant.Code, tenant.IsActive))
                    .SingleOrDefaultAsync(cancellationToken);
            }

            var linked = await (
                    from link in db.ApplicationTenants.AsNoTracking()
                    join tenant in db.Tenants.AsNoTracking() on link.TenantId equals tenant.Id
                    where link.ApplicationId == application.Id
                    select new TenantRef(tenant.Id, tenant.Code, tenant.IsActive))
                .ToListAsync(cancellationToken);

            var chosen = TenantRules.Choose(requestedCode, requestContext.CanManageTenants, requested, linked);
            requestContext.SetTenant(chosen.Id, chosen.Code);
        }

        await RunAsync(next);
    }

    private async Task RunAsync(ResourceExecutionDelegate next)
    {
        var activity = Activity.Current;
        activity?.SetTag("radar.application.code", requestContext.ApplicationCode);
        activity?.SetTag("radar.application.id", requestContext.ApplicationId);
        if (requestContext.TenantId is { } tenantId)
        {
            activity?.SetTag("tenant.id", tenantId);
            activity?.SetTag("radar.tenant.code", requestContext.TenantCode);
        }

        var scope = new Dictionary<string, object?>
        {
            ["applicationId"] = requestContext.ApplicationId,
            ["applicationCode"] = requestContext.ApplicationCode,
            ["tenantId"] = requestContext.TenantId,
            ["tenantCode"] = requestContext.TenantCode,
        };
        if (requestContext.ApiKeyId is { } keyId)
        {
            scope["key_id"] = keyId;
        }

        using (logger.BeginScope(scope))
        {
            await next();
        }
    }

    // A client user acts only for the tenants it is bound to; the application is whichever one serves that tenant.
    private async Task ResolveClientAsync(HttpContext http, bool tenantScoped, CancellationToken cancellationToken)
    {
        requestContext.MarkClient();
        if (!tenantScoped)
        {
            return;
        }

        Guid.TryParse(http.User.FindFirst(PortalRoles.PortalUserClaim)?.Value, out var userId);
        var bound = await (
                from link in db.PortalUserTenants.AsNoTracking()
                join tenant in db.Tenants.AsNoTracking() on link.TenantId equals tenant.Id
                where link.UserId == userId
                select new TenantRef(tenant.Id, tenant.Code, tenant.IsActive))
            .ToListAsync(cancellationToken);
        var requestedCode = http.Request.Headers[TenantRules.TenantHeader].ToString().Trim();
        var requested = bound.FirstOrDefault(tenant => tenant.Code == requestedCode);
        var chosen = TenantRules.Choose(requestedCode, false, requested, bound);

        var applications = await (
                from link in db.ApplicationTenants.AsNoTracking()
                join application in db.Applications.AsNoTracking() on link.ApplicationId equals application.Id
                where link.TenantId == chosen.Id && application.IsActive
                orderby application.Code
                select new { application.Id, application.Code })
            .ToListAsync(cancellationToken);
        var requestedApplication = http.Request.Headers[DevelopmentAuthenticationHandler.ApplicationHeader].ToString().Trim();
        var serving = requestedApplication.Length == 0
            ? applications.FirstOrDefault()
            : applications.FirstOrDefault(application => application.Code == requestedApplication);
        if (serving is null)
        {
            throw new DomainException(RadarErrors.ApplicationNotRegistered, "No active application serves this client.");
        }

        requestContext.SetApplication(serving.Id, serving.Code, canManageTenants: false);
        requestContext.SetTenant(chosen.Id, chosen.Code);
    }

    private Task<ClientApplication?> FindApplicationAsync(ClaimsPrincipal user, HttpRequest request, bool isPortalUser, CancellationToken cancellationToken)
    {
        if (isPortalUser)
        {
            var requested = request.Headers[DevelopmentAuthenticationHandler.ApplicationHeader].ToString().Trim();
            return db.Applications.AsNoTracking().SingleOrDefaultAsync(app => app.Code == requested, cancellationToken);
        }

        if (ApiKeyClaims.IsApiKey(user))
        {
            return Guid.TryParse(user.FindFirst(ApiKeyClaims.ApplicationIdClaim)?.Value, out var keyApplicationId)
                ? db.Applications.AsNoTracking().SingleOrDefaultAsync(app => app.Id == keyApplicationId, cancellationToken)
                : Task.FromResult<ClientApplication?>(null);
        }

        if (user.Identities.Any(identity => identity.IsAuthenticated && identity.AuthenticationType == DevelopmentAuthenticationHandler.SchemeName))
        {
            var code = user.FindFirst(DevelopmentAuthenticationHandler.ApplicationClaim)?.Value;
            return string.IsNullOrWhiteSpace(code)
                ? Task.FromResult<ClientApplication?>(null)
                : db.Applications.AsNoTracking().SingleOrDefaultAsync(app => app.Code == code, cancellationToken);
        }

        var entraAppId = EntraApplicationClaims.Select(type => user.FindFirst(type)?.Value).FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));
        if (entraAppId is null)
        {
            LogNoApplicationClaim(logger);
            return Task.FromResult<ClientApplication?>(null);
        }

        return db.Applications.AsNoTracking().SingleOrDefaultAsync(app => app.EntraAppId == entraAppId, cancellationToken);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The access token has neither azp nor appid, so the calling application is unknown")]
    private static partial void LogNoApplicationClaim(ILogger logger);
}
