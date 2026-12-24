using Asp.Versioning;
using FvIntegrityAi.Chassis.Pagination;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Radar.Api.Catalog;
using Radar.Api.Infrastructure.Security;
using Radar.Api.Tenancy;

namespace Radar.Api.Admin;

/// <summary>EY administration of the applications that call Radar and the tenants each one acts for.</summary>
[ApiController]
[ApiVersion(1.0)]
[Route("api/v{version:apiVersion}/admin/applications")]
[Authorize(Policy = RadarPolicies.ManageTenants)]
[Produces("application/json")]
public sealed class AdminApplicationsController(ApplicationAdministration administration, TenantSourcesService sources) : ControllerBase
{
    /// <summary>Lists the applications with the tenants they can act for.</summary>
    /// <param name="criteria">Page (from 0), size and order (code, name or createdAt).</param>
    /// <param name="active">Only the active (true) or the inactive (false) ones.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    [HttpGet]
    [ProducesResponseType<PageResponse<ApplicationAdminView>>(StatusCodes.Status200OK)]
    public async Task<PageResponse<ApplicationAdminView>> ListAsync([FromQuery] PageCriteria criteria, [FromQuery] bool? active, CancellationToken cancellationToken)
    {
        var page = await administration.ListAsync(criteria, active, cancellationToken);
        return PageResponse<ApplicationAdminView>.From(page);
    }

    /// <summary>Returns an application.</summary>
    /// <param name="code">Application code.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <response code="404">The application does not exist.</response>
    [HttpGet("{code}")]
    [ProducesResponseType<ApplicationAdminView>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public Task<ApplicationAdminView> GetAsync(string code, CancellationToken cancellationToken) =>
        administration.GetAsync(code, cancellationToken);

    /// <summary>Registers an application that will call Radar.</summary>
    /// <remarks>
    /// Radar recognizes it by the client id of its app registration (<c>entraAppId</c>, the azp/appid claim of the token).
    /// Webhooks are signed with the secret <c>Radar:Webhooks:Secrets:{webhookSecretRef}</c>, which is configured separately;
    /// only its name goes here. The application starts with no tenants: link them with <c>PUT {code}/tenants</c>.
    /// </remarks>
    /// <param name="request">The application data.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <response code="201">Application registered.</response>
    /// <response code="400">A value is not valid.</response>
    /// <response code="409">An application with that code or that entraAppId already exists.</response>
    [HttpPost]
    [Consumes("application/json")]
    [ProducesResponseType<ApplicationAdminView>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<ActionResult<ApplicationAdminView>> CreateAsync([FromBody] CreateApplicationRequest request, CancellationToken cancellationToken)
    {
        var application = await administration.CreateAsync(request, cancellationToken);
        return Created(AdminPaths.Application(application.Code, RouteData.Values["version"]?.ToString()), application);
    }

    /// <summary>Changes the data of an application, or activates or deactivates it.</summary>
    /// <param name="code">Application code.</param>
    /// <param name="request">What changes: a field you omit keeps its value and an empty text clears it.</param>
    /// <param name="ifMatch">Optional ETag from a previous read; when it no longer matches, nothing changes and the answer is 412.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <response code="400">A value is not valid, or you tried to deactivate the application you are calling with.</response>
    /// <response code="404">The application does not exist.</response>
    /// <response code="409">Another application already uses that entraAppId.</response>
    /// <response code="412">If-Match was sent and the resource changed since it was read.</response>
    [HttpPatch("{code}")]
    [Consumes("application/json")]
    [ProducesResponseType<ApplicationAdminView>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status412PreconditionFailed, "application/problem+json")]
    public Task<ApplicationAdminView> UpdateAsync(string code, [FromBody] UpdateApplicationRequest request, [FromHeader(Name = "If-Match")] string? ifMatch, CancellationToken cancellationToken) =>
        administration.UpdateAsync(code, request, ifMatch, cancellationToken);

    /// <summary>Replaces the tenants the application can act for.</summary>
    /// <remarks>Send the complete list, for example <c>{"tenants":["demo-a","demo-b"]}</c>; an empty list leaves it with no tenants.</remarks>
    /// <param name="code">Application code.</param>
    /// <param name="request">The tenant codes.</param>
    /// <param name="ifMatch">Optional ETag from a previous read; when it no longer matches, nothing changes and the answer is 412.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <response code="400">The list was not sent or has invalid codes.</response>
    /// <response code="404">The application or one of the tenants does not exist.</response>
    /// <response code="412">If-Match was sent and the resource changed since it was read.</response>
    [HttpPut("{code}/tenants")]
    [Consumes("application/json")]
    [ProducesResponseType<ApplicationAdminView>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status412PreconditionFailed, "application/problem+json")]
    public Task<ApplicationAdminView> ReplaceTenantsAsync(string code, [FromBody] LinkTenantsRequest request, [FromHeader(Name = "If-Match")] string? ifMatch, CancellationToken cancellationToken) =>
        administration.ReplaceTenantsAsync(code, request, ifMatch, cancellationToken);

    /// <summary>Replaces the sources a tenant uses when searching from this application.</summary>
    /// <remarks>
    /// Send the complete list, for example <c>{"sources":["OFAC","SUNAT"]}</c>; an empty list leaves the tenant with no sources
    /// in this application, and its searches will answer 422 NO_SOURCES_SELECTED. The tenant must be linked to the
    /// application (<c>PUT {code}/tenants</c>). It is the same as <c>PUT /api/v1/tenant/sources</c>, but without acting as the tenant.
    /// </remarks>
    /// <param name="code">Application code.</param>
    /// <param name="tenant">Tenant code.</param>
    /// <param name="request">The source codes.</param>
    /// <param name="ifMatch">Optional ETag from a previous read; when it no longer matches, nothing changes and the answer is 412.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <response code="400">The list was not sent or has empty codes.</response>
    /// <response code="403">The application does not act for that tenant.</response>
    /// <response code="404">The application or the tenant does not exist.</response>
    /// <response code="412">If-Match was sent and the application changed since it was read.</response>
    /// <response code="422">A source does not exist in the catalog or is not active.</response>
    [HttpPut("{code}/tenants/{tenant}/sources")]
    [Consumes("application/json")]
    [ProducesResponseType<ApplicationAdminView>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status412PreconditionFailed, "application/problem+json")]
    public async Task<ApplicationAdminView> ReplaceTenantSourcesAsync(string code, string tenant, [FromBody] SelectSourcesRequest request, [FromHeader(Name = "If-Match")] string? ifMatch, CancellationToken cancellationToken)
    {
        var current = await administration.GetAsync(code, cancellationToken);
        EntityTags.Check(ifMatch, Convert.FromHexString(current.Version));
        await sources.ReplaceForAsync(code, tenant, request, cancellationToken);
        return await administration.GetAsync(code, cancellationToken);
    }
}
