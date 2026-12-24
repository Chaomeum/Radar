using Asp.Versioning;
using FvIntegrityAi.Chassis.Pagination;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Radar.Api.Infrastructure.Security;

namespace Radar.Api.Admin;

/// <summary>EY administration of the catalog of sources.</summary>
[ApiController]
[ApiVersion(1.0)]
[Route("api/v{version:apiVersion}/admin/sources")]
[Authorize(Policy = RadarPolicies.ManageSources)]
[Produces("application/json")]
public sealed class AdminSourcesController(SourceAdministration administration, SourceEndpoints endpoints, SourceChanges changes) : ControllerBase
{
    /// <summary>Lists all the sources of the catalog, including inactive ones, with their internal settings.</summary>
    /// <param name="cancellationToken">Cancels the operation.</param>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<SourceAdminView>>(StatusCodes.Status200OK)]
    public Task<IReadOnlyList<SourceAdminView>> ListAsync(CancellationToken cancellationToken) =>
        administration.ListAsync(cancellationToken);

    /// <summary>Changes the description, status or parameters of a source.</summary>
    /// <remarks>
    /// Deactivating a source removes it from the catalog for all tenants: new screenings no longer query it and
    /// requesting it answers 422 SOURCE_NOT_ENABLED. <c>settings</c> replaces the whole object; the workers read it on every
    /// search.
    /// </remarks>
    /// <param name="code">Source code (for example, SUNAT).</param>
    /// <param name="request">What changes; a field you omit keeps its value.</param>
    /// <param name="ifMatch">Optional ETag from a previous read; when it no longer matches, nothing changes and the answer is 412.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <response code="400">A value is out of range or settings is not a JSON object.</response>
    /// <response code="404">The source does not exist.</response>
    /// <response code="412">If-Match was sent and the resource changed since it was read.</response>
    [HttpPatch("{code}")]
    [Consumes("application/json")]
    [ProducesResponseType<SourceAdminView>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status412PreconditionFailed, "application/problem+json")]
    public Task<SourceAdminView> UpdateAsync(string code, [FromBody] UpdateSourceRequest request, [FromHeader(Name = "If-Match")] string? ifMatch, CancellationToken cancellationToken) =>
        administration.UpdateAsync(code, request, ifMatch, cancellationToken);

    /// <summary>Deletes a source from the catalog.</summary>
    /// <remarks>Only if it was never used: if it already has searches or stored results it answers 409 SOURCE_IN_USE and must be disabled instead.</remarks>
    /// <param name="code">Source code (for example, SUNAT).</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <response code="404">The source does not exist.</response>
    /// <response code="409">The source already has history.</response>
    [HttpDelete("{code}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<NoContentResult> DeleteAsync(string code, CancellationToken cancellationToken)
    {
        await administration.DeleteAsync(code, cancellationToken);
        return NoContent();
    }

    /// <summary>Changes one address (a URL key of the settings) of a source.</summary>
    /// <remarks>
    /// The address must be absolute http or https without credentials, on a host the source already uses or that
    /// <c>Radar:Sources:AllowedHosts</c> allows, and never a private address. The change is recorded in the history.
    /// </remarks>
    /// <param name="code">Source code (for example, SUNAT).</param>
    /// <param name="key">Key of the address, as <c>GET /api/v1/sources/{code}/endpoints</c> lists it.</param>
    /// <param name="request">The new address.</param>
    /// <param name="ifMatch">Optional ETag of the source (its <c>version</c>); when it no longer matches, nothing changes and the answer is 412.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <response code="400">The address is not valid.</response>
    /// <response code="404">The source or the key does not exist.</response>
    /// <response code="412">If-Match was sent and the source changed since it was read.</response>
    [HttpPut("{code}/endpoints/{key}")]
    [Consumes("application/json")]
    [ProducesResponseType<SourceEndpointView>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status412PreconditionFailed, "application/problem+json")]
    public Task<SourceEndpointView> ChangeEndpointAsync(string code, string key, [FromBody] UpdateSourceEndpointRequest request, [FromHeader(Name = "If-Match")] string? ifMatch, CancellationToken cancellationToken) =>
        endpoints.ChangeAsync(code, key, request, ifMatch, cancellationToken);

    /// <summary>Restores the address a key started with.</summary>
    /// <remarks>The starting value is the one the key had before its first recorded change; the restore is recorded in the history too.</remarks>
    /// <param name="code">Source code (for example, SUNAT).</param>
    /// <param name="key">Key of the address.</param>
    /// <param name="ifMatch">Optional ETag of the source (its <c>version</c>).</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <response code="404">The source or the key does not exist.</response>
    /// <response code="409">The key was added after the source was created: there is no default value (SOURCE_ENDPOINT_NO_DEFAULT).</response>
    /// <response code="412">If-Match was sent and the source changed since it was read.</response>
    [HttpDelete("{code}/endpoints/{key}")]
    [ProducesResponseType<SourceEndpointView>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status412PreconditionFailed, "application/problem+json")]
    public Task<SourceEndpointView> RestoreEndpointAsync(string code, string key, [FromHeader(Name = "If-Match")] string? ifMatch, CancellationToken cancellationToken) =>
        endpoints.RestoreAsync(code, key, ifMatch, cancellationToken);

    /// <summary>Lists every change of the settings of a source, the latest first; secrets and identifiers show as <c>********</c>.</summary>
    /// <param name="code">Source code (for example, SUNAT).</param>
    /// <param name="criteria">Page (from 0), size and sort (changedAt).</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <response code="404">The source does not exist.</response>
    [HttpGet("{code}/changes")]
    [ProducesResponseType<PageResponse<SourceChangeView>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<PageResponse<SourceChangeView>> ListChangesAsync(string code, [FromQuery] PageCriteria criteria, CancellationToken cancellationToken) =>
        PageResponse<SourceChangeView>.From(await changes.ListAsync(code, criteria, addressesOnly: false, cancellationToken));
}
