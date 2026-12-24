using Asp.Versioning;
using FvIntegrityAi.Chassis.Pagination;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Radar.Api.Domain.Screening;
using Radar.Api.Infrastructure.Persistence;
using Radar.Api.Infrastructure.RateLimiting;
using Radar.Api.Infrastructure.Security;
using Radar.Api.Tenancy;
using Radar.Contracts;

namespace Radar.Api.Screening;

/// <summary>Screenings: the search of a subject in the sources chosen by the client.</summary>
[ApiController]
[ApiVersion(1.0)]
[Route("api/v{version:apiVersion}/screenings")]
[TenantScoped]
[Produces("application/json")]
public sealed class ScreeningsController(ScreeningService service, ScreeningQueries queries, ScreeningCancellation cancellation) : ControllerBase
{
    public const string IdempotencyKeyHeader = "Idempotency-Key";
    public const string IdempotencyReplayedHeader = "Idempotency-Replayed";

    /// <summary>Creates a screening: searches the subject in the sources the tenant selected.</summary>
    /// <remarks>
    /// Only the name, type (Company or Person), country and document (taxId) are required. Optionally send <c>subject.documentType</c>
    /// (RUC, DNI, NIT…) to record which document the number is; sources keep searching by taxId. Sources that need a value
    /// that was not sent (for example, SUNAT without a RUC) end up Skipped with their reason and do not block the others. Searches
    /// run in the background: poll the screening or wait for the webhook. If you send <c>sources</c>, only those are searched,
    /// and they must be among the sources selected by the tenant.
    /// </remarks>
    /// <param name="request">The subject and, optionally, the sources to search and your reference.</param>
    /// <param name="idempotencyKey">Key to retry without duplicating: with the same key and the same body it returns the screening already created (200). Up to 100 characters (letters, digits and _ . : -), scoped to your application and tenant, and kept for 24 hours.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <response code="201">Screening created.</response>
    /// <response code="200">A screening with that Idempotency-Key and the same body already existed.</response>
    /// <response code="400">A subject field is missing or invalid, or the tenant is missing.</response>
    /// <response code="403">The application is not registered or cannot act for that tenant.</response>
    /// <response code="409">The Idempotency-Key was already used with a different body.</response>
    /// <response code="422">The tenant has no selected sources, or you requested a source it did not select.</response>
    /// <response code="429">The tenant reached its limit of screenings a minute (RATE_LIMITED); retry after Retry-After.</response>
    [HttpPost]
    [Authorize(Policy = RadarPolicies.CreateScreenings)]
    [ApiKeyAccess]
    [CreatesScreenings]
    [Consumes("application/json")]
    [ProducesResponseType<ScreeningResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ScreeningResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
    public async Task<ActionResult<ScreeningResponse>> CreateAsync(
        [FromBody] CreateScreeningRequest request,
        [FromHeader(Name = IdempotencyKeyHeader)] string? idempotencyKey,
        CancellationToken cancellationToken)
    {
        var creation = await service.CreateAsync(request, idempotencyKey, cancellationToken);
        var response = await queries.GetAsync(creation.Id, cancellationToken);
        if (creation.Replayed)
        {
            Response.Headers[IdempotencyReplayedHeader] = "true";
            return Ok(response);
        }

        return Created(ScreeningPaths.Screening(creation.Id, RouteData.Values["version"]?.ToString()), response);
    }

    /// <summary>Lists the tenant's screenings, newest first.</summary>
    /// <param name="criteria">Page (from 0), size and sort (requestedAt, completedAt or status).</param>
    /// <param name="externalReference">Only those with this external reference.</param>
    /// <param name="status">Only those with this status.</param>
    /// <param name="subjectName">Only those whose subject name contains this text.</param>
    /// <param name="subjectType">Only those of this subject type (Company or Person).</param>
    /// <param name="requestedBy">Only those requested by someone whose email (or application code) contains this text.</param>
    /// <param name="requestedFrom">Only those requested at or after this instant (ISO 8601).</param>
    /// <param name="requestedTo">Only those requested before this instant (ISO 8601).</param>
    /// <param name="origin">Only those started this way: Manual or Automatic (scheduled monitoring).</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    [HttpGet]
    [Authorize(Policy = RadarPolicies.ReadScreenings)]
    [ApiKeyAccess]
    [ProducesResponseType<PageResponse<ScreeningListItem>>(StatusCodes.Status200OK)]
    public async Task<PageResponse<ScreeningListItem>> ListAsync(
        [FromQuery] PageCriteria criteria,
        [FromQuery] string? externalReference,
        [FromQuery] ScreeningStatus? status,
        [FromQuery] string? subjectName,
        [FromQuery] SubjectType? subjectType,
        [FromQuery] string? requestedBy,
        [FromQuery] DateTimeOffset? requestedFrom,
        [FromQuery] DateTimeOffset? requestedTo,
        [FromQuery] ScreeningOrigin? origin,
        CancellationToken cancellationToken)
    {
        var page = await queries.ListAsync(criteria, new ScreeningFilter(externalReference, status, subjectName, subjectType, requestedBy, requestedFrom, requestedTo, origin), cancellationToken);
        return PageResponse<ScreeningListItem>.From(page);
    }

    /// <summary>Returns a screening and the state of the search in each source.</summary>
    /// <param name="id">Screening id.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <response code="404">It does not exist for this tenant.</response>
    [HttpGet("{id:guid}")]
    [Authorize(Policy = RadarPolicies.ReadScreenings)]
    [ApiKeyAccess]
    [ProducesResponseType<ScreeningResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public Task<ScreeningResponse> GetAsync(Guid id, CancellationToken cancellationToken) =>
        queries.GetAsync(id, cancellationToken);

    /// <summary>Cancels a screening in progress: sources that have not answered yet are closed as Failed with the code Cancelled.</summary>
    /// <remarks>What already answered is kept. If the screening had already finished, nothing changes.</remarks>
    /// <param name="id">Screening id.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <response code="404">It does not exist for this tenant.</response>
    [HttpPost("{id:guid}/cancel")]
    [Authorize(Policy = RadarPolicies.CreateScreenings)]
    [ApiKeyAccess]
    [ProducesResponseType<ScreeningResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<ScreeningResponse> CancelAsync(Guid id, CancellationToken cancellationToken)
    {
        await cancellation.CancelAsync(id, cancellationToken);
        return await queries.GetAsync(id, cancellationToken);
    }

    /// <summary>Returns the results: per source, what it answered (payload), the normalized findings and the evidence.</summary>
    /// <remarks>The riskLevel of each subject is the highest severity among its findings, or None if it has none.</remarks>
    /// <param name="id">Screening id.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <response code="404">It does not exist for this tenant.</response>
    [HttpGet("{id:guid}/results")]
    [Authorize(Policy = RadarPolicies.ReadScreenings)]
    [ApiKeyAccess]
    [ProducesResponseType<ScreeningResultsResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public Task<ScreeningResultsResponse> GetResultsAsync(Guid id, CancellationToken cancellationToken) =>
        queries.GetResultsAsync(id, cancellationToken);

    /// <summary>Returns the PDF report of a finished screening: executive summary first, then the detail of every source.</summary>
    /// <remarks>For automatic (monitoring) screenings it also lists what changed against the previous search of the same third party.</remarks>
    /// <param name="id">Screening id.</param>
    /// <param name="reports">The report generator.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <response code="404">It does not exist for this tenant.</response>
    /// <response code="409">The screening has not finished yet.</response>
    [HttpGet("{id:guid}/report.pdf")]
    [Authorize(Policy = RadarPolicies.ReadScreenings)]
    [Produces("application/pdf")]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, "application/pdf")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> GetReportAsync(Guid id, [FromServices] Radar.Api.Reports.ScreeningReportService reports, CancellationToken cancellationToken) =>
        File(await reports.CreatePdfAsync(id, cancellationToken), "application/pdf", $"radar-reporte-{id:N}.pdf");
}
