using Asp.Versioning;
using FvIntegrityAi.Chassis.Pagination;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Radar.Api.Domain.Screening;
using Radar.Api.Domain.Suppliers;
using Radar.Api.Infrastructure.RateLimiting;
using Radar.Api.Infrastructure.Security;
using Radar.Api.Screening;
using Radar.Api.Tenancy;

namespace Radar.Api.Suppliers;

/// <summary>The portfolio of suppliers of a client (tenant): maintained one by one or loaded from an Excel file, and screened in bulk.</summary>
[ApiController]
[ApiVersion(1.0)]
[Route("api/v{version:apiVersion}/suppliers")]
[TenantScoped]
[Produces("application/json")]
public sealed class SuppliersController(SupplierService service, SupplierImportService imports, SupplierScreeningService screening) : ControllerBase
{
    private const long RequestLimitBytes = 10 * 1024 * 1024;

    /// <summary>Lists the suppliers of the tenant, by name.</summary>
    /// <param name="criteria">Page (from 0), size and sort (name, createdAt, lastScreenedAt or country).</param>
    /// <param name="q">Text contained in the name or the tax id.</param>
    /// <param name="status">Only suppliers with this status.</param>
    /// <param name="hasFindings">true: only those whose latest screening found something; false: the rest.</param>
    /// <param name="country">Only this ISO country code.</param>
    /// <param name="documentType">Only this document type (RUC, DNI, ...).</param>
    /// <param name="thirdPartyType">Only this kind of third party (Supplier, Customer, Partner, Other).</param>
    /// <param name="sector">Only this sector of the catalogue.</param>
    /// <param name="riskLevel">Only this risk level of the latest screening.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    [HttpGet]
    [Authorize(Policy = RadarPolicies.ReadScreenings)]
    [ProducesResponseType<PageResponse<SupplierView>>(StatusCodes.Status200OK)]
    public async Task<PageResponse<SupplierView>> ListAsync(
        [FromQuery] PageCriteria criteria,
        [FromQuery] string? q,
        [FromQuery] SupplierStatus? status,
        [FromQuery] bool? hasFindings,
        [FromQuery] string? country,
        [FromQuery] string? documentType,
        [FromQuery] string? thirdPartyType,
        [FromQuery] string? sector,
        [FromQuery] RiskLevel? riskLevel,
        CancellationToken cancellationToken) =>
        PageResponse<SupplierView>.From(await service.ListAsync(criteria, new SupplierFilter(q, status, hasFindings, country, documentType, thirdPartyType, sector, riskLevel), cancellationToken));

    /// <summary>Downloads the inventory of third parties as an Excel (.xlsx) file with Spanish headers; it respects the same filters as the list.</summary>
    /// <remarks>It has every matching row up to <c>Radar:Suppliers:MaxExportRows</c>, ordered by legal name.</remarks>
    /// <param name="q">Text contained in the legal name, trade name or document number.</param>
    /// <param name="status">Only suppliers with this status.</param>
    /// <param name="hasFindings">true: only those whose latest screening found something; false: the rest.</param>
    /// <param name="country">Only this ISO country code.</param>
    /// <param name="documentType">Only this document type (RUC, DNI, ...).</param>
    /// <param name="thirdPartyType">Only this kind of third party.</param>
    /// <param name="sector">Only this sector.</param>
    /// <param name="riskLevel">Only this risk level of the latest screening.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    [HttpGet("export.xlsx")]
    [Authorize(Policy = RadarPolicies.ReadScreenings)]
    [Produces(SupplierTemplate.ContentType)]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, SupplierTemplate.ContentType)]
    public async Task<FileContentResult> ExportAsync(
        [FromQuery] string? q,
        [FromQuery] SupplierStatus? status,
        [FromQuery] bool? hasFindings,
        [FromQuery] string? country,
        [FromQuery] string? documentType,
        [FromQuery] string? thirdPartyType,
        [FromQuery] string? sector,
        [FromQuery] RiskLevel? riskLevel,
        CancellationToken cancellationToken)
    {
        var rows = await service.ExportAsync(new SupplierFilter(q, status, hasFindings, country, documentType, thirdPartyType, sector, riskLevel), cancellationToken);
        return File(SupplierInventoryWorkbook.Build(rows), SupplierTemplate.ContentType, SupplierInventoryWorkbook.FileName);
    }

    /// <summary>Lists the screenings of a supplier, newest first (manual and automatic).</summary>
    /// <param name="id">Supplier id.</param>
    /// <param name="criteria">Page (from 0), size and sort.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <response code="404">It does not exist for this tenant.</response>
    [HttpGet("{id:guid}/screenings")]
    [Authorize(Policy = RadarPolicies.ReadScreenings)]
    [ProducesResponseType<PageResponse<ScreeningListItem>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<PageResponse<ScreeningListItem>> ListScreeningsAsync(Guid id, [FromQuery] PageCriteria criteria, CancellationToken cancellationToken) =>
        PageResponse<ScreeningListItem>.From(await service.ListScreeningsAsync(id, criteria, cancellationToken));

    /// <summary>Returns a supplier.</summary>
    /// <param name="id">Supplier id.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <response code="404">It does not exist for this tenant.</response>
    [HttpGet("{id:guid}")]
    [Authorize(Policy = RadarPolicies.ReadScreenings)]
    [ProducesResponseType<SupplierView>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public Task<SupplierView> GetAsync(Guid id, CancellationToken cancellationToken) => service.GetAsync(id, cancellationToken);

    /// <summary>Adds a supplier.</summary>
    /// <param name="request">The four parameters of a screening.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <response code="400">A field is missing or invalid.</response>
    /// <response code="409">The client already has that supplier.</response>
    [HttpPost]
    [Authorize(Policy = RadarPolicies.CreateScreenings)]
    [Consumes("application/json")]
    [ProducesResponseType<SupplierView>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<ActionResult<SupplierView>> CreateAsync([FromBody] SupplierRequest request, CancellationToken cancellationToken)
    {
        var created = await service.CreateAsync(request, cancellationToken);
        return Created(Path(created.Id), created);
    }

    /// <summary>Replaces the four parameters of a supplier; its latest result is cleared when they change.</summary>
    /// <param name="id">Supplier id.</param>
    /// <param name="request">The four parameters of a screening.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <response code="400">A field is missing or invalid.</response>
    /// <response code="404">It does not exist for this tenant.</response>
    /// <response code="409">Another supplier of the client has that identity.</response>
    [HttpPut("{id:guid}")]
    [Authorize(Policy = RadarPolicies.CreateScreenings)]
    [Consumes("application/json")]
    [ProducesResponseType<SupplierView>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public Task<SupplierView> UpdateAsync(Guid id, [FromBody] SupplierRequest request, CancellationToken cancellationToken) => service.UpdateAsync(id, request, cancellationToken);

    /// <summary>Archives a supplier: it stays listed but is left out of bulk screenings. It is idempotent.</summary>
    /// <param name="id">Supplier id.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <response code="404">It does not exist for this tenant.</response>
    [HttpPost("{id:guid}/archive")]
    [Authorize(Policy = RadarPolicies.CreateScreenings)]
    [ProducesResponseType<SupplierView>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public Task<SupplierView> ArchiveAsync(Guid id, CancellationToken cancellationToken) => service.SetStatusAsync(id, SupplierStatus.Archived, cancellationToken);

    /// <summary>Restores an archived supplier. It is idempotent.</summary>
    /// <param name="id">Supplier id.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <response code="404">It does not exist for this tenant.</response>
    [HttpPost("{id:guid}/restore")]
    [Authorize(Policy = RadarPolicies.CreateScreenings)]
    [ProducesResponseType<SupplierView>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public Task<SupplierView> RestoreAsync(Guid id, CancellationToken cancellationToken) => service.SetStatusAsync(id, SupplierStatus.Active, cancellationToken);

    /// <summary>Returns the results of the latest screening of a supplier.</summary>
    /// <param name="id">Supplier id.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <response code="404">The supplier does not exist for this tenant, or it has not been screened yet.</response>
    [HttpGet("{id:guid}/results")]
    [Authorize(Policy = RadarPolicies.ReadScreenings)]
    [ProducesResponseType<ScreeningResultsResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public Task<ScreeningResultsResponse> GetResultsAsync(Guid id, CancellationToken cancellationToken) => service.GetResultsAsync(id, cancellationToken);

    /// <summary>Loads suppliers from an Excel (.xlsx) file.</summary>
    /// <remarks>
    /// The header has name, type, country and taxId (the Spanish column names are also accepted) and, optionally, tradeName, documentType, thirdPartyType and sector (see the template); a file of the four old columns still loads. Valid rows are created or updated by identity (country and
    /// tax id; without tax id, country, type and name), so uploading the same file again changes nothing. Invalid rows are skipped and listed with
    /// their row number, field and code. A file that is not a valid workbook, has a wrong header or no rows is rejected as a whole.
    /// </remarks>
    /// <param name="file">The .xlsx file (multipart field <c>file</c>).</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <response code="400">The file is not a valid .xlsx, its header is wrong or it has no rows.</response>
    /// <response code="413">The file is too large or has too many rows.</response>
    [HttpPost("import")]
    [Authorize(Policy = RadarPolicies.CreateScreenings)]
    [RequestSizeLimit(RequestLimitBytes)]
    [Consumes("multipart/form-data")]
    [ProducesResponseType<SupplierImportView>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status413PayloadTooLarge, "application/problem+json")]
    public async Task<SupplierImportView> ImportAsync(IFormFile file, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(file);
        await using var stream = file.OpenReadStream();
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer, cancellationToken);
        var actor = await imports.ActorAsync(User, cancellationToken);
        return await imports.ImportAsync(file.FileName, file.ContentType, buffer.ToArray(), actor, cancellationToken);
    }

    /// <summary>Lists the imports of the tenant, newest first.</summary>
    /// <param name="criteria">Page (from 0), size and sort (createdAt).</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    [HttpGet("imports")]
    [Authorize(Policy = RadarPolicies.ReadScreenings)]
    [ProducesResponseType<PageResponse<SupplierImportView>>(StatusCodes.Status200OK)]
    public async Task<PageResponse<SupplierImportView>> ListImportsAsync([FromQuery] PageCriteria criteria, CancellationToken cancellationToken) =>
        PageResponse<SupplierImportView>.From(await imports.ListAsync(criteria, cancellationToken));

    /// <summary>Returns an import with the rows that were rejected.</summary>
    /// <param name="id">Import id.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <response code="404">It does not exist for this tenant.</response>
    [HttpGet("imports/{id:guid}")]
    [Authorize(Policy = RadarPolicies.ReadScreenings)]
    [ProducesResponseType<SupplierImportView>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public Task<SupplierImportView> GetImportAsync(Guid id, CancellationToken cancellationToken) => imports.GetAsync(id, cancellationToken);

    /// <summary>Downloads the Excel template: header, an example row, drop-downs for type and country, and the list of country codes.</summary>
    [HttpGet("template")]
    [Authorize(Policy = RadarPolicies.ReadScreenings)]
    [Produces(SupplierTemplate.ContentType)]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, SupplierTemplate.ContentType)]
    public FileContentResult Template() => File(SupplierTemplate.Build(), SupplierTemplate.ContentType, SupplierTemplate.FileName);

    /// <summary>Screens the chosen suppliers, or all the active ones, creating one screening each.</summary>
    /// <remarks>
    /// Each screening is created like <c>POST /api/v1/screenings</c> (same sources, limits and results) with the external reference
    /// <c>supplier:{id}</c>. A supplier that fails does not stop the rest: it is listed in <c>failed</c>. Archived suppliers are left out.
    /// </remarks>
    /// <param name="request">The supplier ids or <c>all</c>, and optionally the sources.</param>
    /// <param name="idempotencyKey">Optional key (up to 60 characters) to retry without duplicating.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <response code="400">Neither or both of supplierIds and all were sent.</response>
    /// <response code="404">A supplier does not exist for this tenant.</response>
    /// <response code="422">More suppliers than the limit of one request, or the tenant has no selected sources.</response>
    /// <response code="429">
    /// The tenant reached its limit of screenings a minute (RATE_LIMITED); retry after Retry-After. Each supplier counts as one
    /// screening, and <c>all</c> as the whole limit.
    /// </response>
    [HttpPost("screenings")]
    [Authorize(Policy = RadarPolicies.CreateScreenings)]
    [CreatesScreenings]
    [Consumes("application/json")]
    [ProducesResponseType<ScreenSuppliersResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
    public Task<ScreenSuppliersResponse> ScreenAsync(
        [FromBody] ScreenSuppliersRequest request,
        [FromHeader(Name = ScreeningsController.IdempotencyKeyHeader)] string? idempotencyKey,
        CancellationToken cancellationToken) => screening.ScreenAsync(request, idempotencyKey, cancellationToken);

    private string Path(Guid id) => $"/api/v{RouteData.Values["version"]}/suppliers/{id}";
}
