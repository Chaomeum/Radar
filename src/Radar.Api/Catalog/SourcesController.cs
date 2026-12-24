using Asp.Versioning;
using FvIntegrityAi.Chassis.Pagination;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Radar.Api.Admin;
using Radar.Api.Infrastructure.Security;
using Radar.Api.Tenancy;

namespace Radar.Api.Catalog;

/// <summary>Catalog of sources that EY offers, with the selection of the current tenant.</summary>
[ApiController]
[ApiVersion(1.0)]
[Route("api/v{version:apiVersion}/sources")]
[TenantScoped]
[Produces("application/json")]
public sealed class SourcesController(CatalogQueries queries, SourceEndpoints endpoints, SourceChanges changes, RequestContext context) : ControllerBase
{
    /// <summary>Lists the active sources of the catalog and marks the ones the tenant chose.</summary>
    /// <remarks>
    /// Each source states which subject types it applies to and which data it needs (for example, SUNAT requires a valid RUC).
    /// The tenant chooses its own with <c>PUT /api/v1/tenant/sources</c>. A user with the Client role gets only the sources assigned to its tenant (read-only).
    /// </remarks>
    /// <param name="cancellationToken">Cancels the operation.</param>
    [HttpGet]
    [Authorize(Policy = RadarPolicies.ReadCatalog)]
    [ProducesResponseType<IReadOnlyList<SourceView>>(StatusCodes.Status200OK)]
    public async Task<IReadOnlyList<SourceView>> ListAsync(CancellationToken cancellationToken)
    {
        var sources = await queries.ListSourcesAsync(context.RequiredApplicationId, context.RequiredTenantId, cancellationToken);
        // A client person only sees the sources EY assigned to it; the rest of the catalog is not theirs to browse.
        return context.IsClient ? [.. sources.Where(source => source.Selected)] : sources;
    }

    /// <summary>Lists the addresses a source queries: the keys of its settings that are URLs, never any other setting.</summary>
    /// <remarks>For administrators and operators (<c>Sources.Select</c>); a Client user or an API key gets 403. The official public site of a source is <c>websiteUrl</c> in the catalog.</remarks>
    /// <param name="code">Source code (for example, SUNAT).</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <response code="404">The source does not exist.</response>
    [HttpGet("{code}/endpoints")]
    [Authorize(Policy = RadarPolicies.SelectSources)]
    [ProducesResponseType<IReadOnlyList<SourceEndpointView>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public Task<IReadOnlyList<SourceEndpointView>> ListEndpointsAsync(string code, CancellationToken cancellationToken) =>
        endpoints.ListAsync(code, cancellationToken);

    /// <summary>Lists the changes of the addresses of a source, the latest first.</summary>
    /// <remarks>For administrators and operators (<c>Sources.Select</c>); a Client user or an API key gets 403. Other settings are not included.</remarks>
    /// <param name="code">Source code (for example, SUNAT).</param>
    /// <param name="criteria">Page (from 0), size and sort (changedAt).</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <response code="404">The source does not exist.</response>
    [HttpGet("{code}/endpoints/changes")]
    [Authorize(Policy = RadarPolicies.SelectSources)]
    [ProducesResponseType<PageResponse<SourceChangeView>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<PageResponse<SourceChangeView>> ListEndpointChangesAsync(string code, [FromQuery] PageCriteria criteria, CancellationToken cancellationToken) =>
        PageResponse<SourceChangeView>.From(await changes.ListAsync(code, criteria, addressesOnly: true, cancellationToken));
}
