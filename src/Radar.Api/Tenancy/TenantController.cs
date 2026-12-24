using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Radar.Api.Catalog;
using Radar.Api.Infrastructure.Security;

namespace Radar.Api.Tenancy;

/// <summary>The current tenant: who it is and which sources it uses.</summary>
[ApiController]
[ApiVersion(1.0)]
[Route("api/v{version:apiVersion}/tenant")]
[TenantScoped]
[Produces("application/json")]
public sealed class TenantController(TenantSourcesService service) : ControllerBase
{
    /// <summary>Returns the current tenant, the calling application and the sources the tenant chose.</summary>
    /// <remarks>
    /// The tenant comes from the <c>X-Radar-Tenant</c> header; if the application acts for a single tenant, it need not be sent.
    /// </remarks>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <response code="400">The application acts for several tenants and you did not say which.</response>
    /// <response code="403">The application is not registered or cannot act for that tenant.</response>
    [HttpGet]
    [Authorize(Policy = RadarPolicies.ReadCatalog)]
    [ProducesResponseType<TenantView>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    public Task<TenantView> GetAsync(CancellationToken cancellationToken) => service.GetAsync(cancellationToken);

    /// <summary>Replaces the sources the tenant uses.</summary>
    /// <remarks>
    /// Send the complete list, for example <c>{"sources":["OFAC","ONU","AM"]}</c>. An empty list leaves the tenant without
    /// sources, and its screenings will answer 422 NO_SOURCES_SELECTED. New sources of the catalog are not selected
    /// for anyone until the tenant chooses them.
    /// </remarks>
    /// <param name="request">The codes of the chosen sources.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <response code="200">The catalog with the new selection marked.</response>
    /// <response code="400">The list was not sent or has empty codes.</response>
    /// <response code="422">A code does not exist in the catalog or the source is not active.</response>
    [HttpPut("sources")]
    [Authorize(Policy = RadarPolicies.SelectSources)]
    [ApiKeyAccess]
    [Consumes("application/json")]
    [ProducesResponseType<IReadOnlyList<SourceView>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    public Task<IReadOnlyList<SourceView>> ReplaceSourcesAsync([FromBody] SelectSourcesRequest request, CancellationToken cancellationToken) =>
        service.ReplaceAsync(request, cancellationToken);
}
