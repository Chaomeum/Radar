using Asp.Versioning;
using FvIntegrityAi.Chassis.Errors;
using FvIntegrityAi.Chassis.Pagination;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Radar.Api.Catalog;
using Radar.Api.Infrastructure.Security;
using Radar.Api.Tenancy;

namespace Radar.Api.Admin;

/// <summary>EY administration of the tenants while there is no portal.</summary>
[ApiController]
[ApiVersion(1.0)]
[Route("api/v{version:apiVersion}/admin/tenants")]
[Authorize(Policy = RadarPolicies.ManageTenants)]
[Produces("application/json")]
public sealed class AdminTenantsController(TenantAdministration administration, TenantLogoStore logos) : ControllerBase
{
    // Room for the multipart envelope around the largest logo; the image itself is checked against TenantLogoImage.MaxBytes.
    private const long RequestLimitBytes = 1024 * 1024;

    /// <summary>Lists the tenants with the applications that act for them.</summary>
    /// <param name="criteria">Page (from 0), size and order (code, name or createdAt).</param>
    /// <param name="active">Only the active (true) or the inactive (false) ones.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    [HttpGet]
    [ProducesResponseType<PageResponse<TenantAdminView>>(StatusCodes.Status200OK)]
    public async Task<PageResponse<TenantAdminView>> ListAsync([FromQuery] PageCriteria criteria, [FromQuery] bool? active, CancellationToken cancellationToken)
    {
        var page = await administration.ListAsync(criteria, active, cancellationToken);
        return PageResponse<TenantAdminView>.From(page);
    }

    /// <summary>Returns a tenant.</summary>
    /// <param name="code">Tenant code.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <response code="404">The tenant does not exist.</response>
    [HttpGet("{code}")]
    [ProducesResponseType<TenantAdminView>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public Task<TenantAdminView> GetAsync(string code, CancellationToken cancellationToken) =>
        administration.GetAsync(code, cancellationToken);

    /// <summary>Creates a tenant.</summary>
    /// <remarks>
    /// The tenant starts with no sources: it chooses them with <c>PUT /api/v1/tenant/sources</c> (acting for it with the
    /// <c>X-Radar-Tenant</c> header). For an application to act for it, link it with
    /// <c>PUT /api/v1/admin/applications/{code}/tenants</c>.
    /// </remarks>
    /// <param name="request">Tenant code and name.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <response code="201">Tenant created.</response>
    /// <response code="400">The code or the name is not valid.</response>
    /// <response code="409">A tenant with that code already exists.</response>
    [HttpPost]
    [Consumes("application/json")]
    [ProducesResponseType<TenantAdminView>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<ActionResult<TenantAdminView>> CreateAsync([FromBody] CreateTenantRequest request, CancellationToken cancellationToken)
    {
        var tenant = await administration.CreateAsync(request, cancellationToken);
        return Created(AdminPaths.Tenant(tenant.Code, RouteData.Values["version"]?.ToString()), tenant);
    }

    /// <summary>Changes the name of a tenant, or activates or deactivates it.</summary>
    /// <param name="code">Tenant code.</param>
    /// <param name="request">What changes; a field you omit keeps its value.</param>
    /// <param name="ifMatch">Optional ETag from a previous read; when it no longer matches, nothing changes and the answer is 412.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <response code="400">The name is not valid.</response>
    /// <response code="404">The tenant does not exist.</response>
    /// <response code="412">If-Match was sent and the resource changed since it was read.</response>
    [HttpPatch("{code}")]
    [Consumes("application/json")]
    [ProducesResponseType<TenantAdminView>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status412PreconditionFailed, "application/problem+json")]
    public Task<TenantAdminView> UpdateAsync(string code, [FromBody] UpdateTenantRequest request, [FromHeader(Name = "If-Match")] string? ifMatch, CancellationToken cancellationToken) =>
        administration.UpdateAsync(code, request, ifMatch, cancellationToken);

    /// <summary>Uploads (or replaces) the logo of a client.</summary>
    /// <remarks>
    /// One logo per client, whatever the application. PNG, JPEG or WebP of up to 256 KB; the format is recognised by the
    /// content, so a file whose declared type contradicts it is rejected, and SVG is never accepted. The answer carries the
    /// new <c>logoVersion</c>; the image is read with <c>GET /api/v1/me/tenants/{code}/logo</c>.
    /// </remarks>
    /// <param name="code">Tenant code.</param>
    /// <param name="file">The image (multipart field <c>file</c>).</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <response code="400">No file was sent, or it is empty.</response>
    /// <response code="404">The tenant does not exist.</response>
    /// <response code="413">The image is larger than 256 KB.</response>
    /// <response code="415">The image is not PNG, JPEG or WebP, or its content contradicts its declared type.</response>
    [HttpPut("{code}/logo")]
    [RequestSizeLimit(RequestLimitBytes)]
    [Consumes("multipart/form-data")]
    [ProducesResponseType<TenantAdminView>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status413PayloadTooLarge, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status415UnsupportedMediaType, "application/problem+json")]
    public async Task<TenantAdminView> UploadLogoAsync(string code, IFormFile? file, CancellationToken cancellationToken)
    {
        if (file is null || file.Length == 0)
        {
            throw new DomainException(RadarErrors.TenantLogoInvalid, "Send the image in the multipart field 'file'.");
        }

        TenantLogoImage.CheckLength(file.Length);
        await using var stream = file.OpenReadStream();
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer, cancellationToken);
        var tenantCode = await logos.SaveAsync(code, buffer.ToArray(), file.ContentType, cancellationToken);
        return await administration.GetAsync(tenantCode, cancellationToken);
    }

    /// <summary>Removes the logo of a client; the portal then shows its seal. It is idempotent.</summary>
    /// <param name="code">Tenant code.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <response code="204">The client has no logo now.</response>
    /// <response code="404">The tenant does not exist.</response>
    [HttpDelete("{code}/logo")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> DeleteLogoAsync(string code, CancellationToken cancellationToken)
    {
        await logos.DeleteAsync(code, cancellationToken);
        return NoContent();
    }
}
