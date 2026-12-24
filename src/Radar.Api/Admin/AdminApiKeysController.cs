using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Radar.Api.Infrastructure.Security;

namespace Radar.Api.Admin;

/// <summary>EY administration of the API keys of an application (ADR 0013). The keys do not authenticate requests yet.</summary>
[ApiController]
[ApiVersion(1.0)]
[Route("api/v{version:apiVersion}/admin/applications/{code}/api-keys")]
[Authorize(Policy = RadarPolicies.ManageTenants)]
[Produces("application/json")]
public sealed class AdminApiKeysController(ApiKeyAdministration administration) : ControllerBase
{
    /// <summary>Issues an API key for the application.</summary>
    /// <remarks>
    /// The response carries the complete key (<c>key</c>) and it is the only time it is shown: store it right away.
    /// Radar keeps only its SHA-256. An application can have up to two active keys, so one can be rotated without downtime.
    /// </remarks>
    /// <param name="code">Application code.</param>
    /// <param name="request">The roles (<c>Screenings.Create</c>, <c>Screenings.Read</c>, <c>Sources.Select</c>) and the days until it expires (1 to 365, 180 by default).</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <response code="201">Key issued.</response>
    /// <response code="400">A role is missing or not allowed (API_KEY_ROLE_NOT_ALLOWED), or expiresInDays is out of range.</response>
    /// <response code="404">The application does not exist.</response>
    /// <response code="409">The application already has two active keys (API_KEY_LIMIT_REACHED).</response>
    [HttpPost]
    [Consumes("application/json")]
    [ProducesResponseType<ApiKeyIssuedView>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<ActionResult<ApiKeyIssuedView>> IssueAsync(string code, [FromBody] IssueApiKeyRequest request, CancellationToken cancellationToken)
    {
        var issued = await administration.IssueAsync(code, request, cancellationToken);
        Response.Headers.CacheControl = "no-store";
        var location = $"{AdminPaths.Application(code.Trim(), RouteData.Values["version"]?.ToString())}/api-keys/{issued.Id}";
        return Created(location, issued);
    }

    /// <summary>Lists the API keys of the application, newest first. It never returns the secret nor its hash.</summary>
    /// <param name="code">Application code.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <response code="404">The application does not exist.</response>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<ApiKeyView>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public Task<IReadOnlyList<ApiKeyView>> ListAsync(string code, CancellationToken cancellationToken) =>
        administration.ListAsync(code, cancellationToken);

    /// <summary>Revokes an API key; it stops being valid on the next request. Revoking a revoked key also answers 204.</summary>
    /// <param name="code">Application code.</param>
    /// <param name="id">Id of the key record (not the key).</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <response code="204">The key is revoked.</response>
    /// <response code="404">The application does not exist, or the key is not one of its keys.</response>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<NoContentResult> RevokeAsync(string code, Guid id, CancellationToken cancellationToken)
    {
        await administration.RevokeAsync(code, id, cancellationToken);
        return NoContent();
    }
}
