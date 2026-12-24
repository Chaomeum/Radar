using Asp.Versioning;
using FvIntegrityAi.Chassis.Errors;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Radar.Api.Infrastructure.Evidences;
using Radar.Api.Infrastructure.Persistence;
using Radar.Api.Infrastructure.Security;
using Radar.Api.Tenancy;
using Radar.Contracts;

namespace Radar.Api.Results;

/// <summary>Evidences: the captures, PDFs and pages saved when a source was consulted.</summary>
[ApiController]
[ApiVersion(1.0)]
[Route("api/v{version:apiVersion}/evidences")]
[TenantScoped]
public sealed class EvidencesController(RadarDbContext db, RequestContext context, IEvidenceReader reader) : ControllerBase
{
    /// <summary>Downloads an evidence (capture, PDF or HTML page) of a result.</summary>
    /// <remarks>The link comes in <c>evidences[].href</c> of the results. It downloads as an attachment.</remarks>
    /// <param name="id">Evidence id.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <response code="200">The evidence file.</response>
    /// <response code="404">It does not exist for this tenant.</response>
    [HttpGet("{id:guid}/content")]
    [Authorize(Policy = RadarPolicies.ReadScreenings)]
    [ApiKeyAccess]
    [ProducesResponseType(typeof(Stream), StatusCodes.Status200OK, "application/octet-stream", "image/png", "application/pdf", "text/html")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> GetContentAsync(Guid id, CancellationToken cancellationToken)
    {
        // With an API key the evidence must belong to a result that a screening of the key's application produced or
        // reused from the cache (several screenings share a result); others look like missing. EXISTS keeps one row per evidence.
        var visibleScreenings = db.ScreeningRequests.AsNoTracking().VisibleTo(context);
        var evidence = await db.Evidences.AsNoTracking()
            .Where(candidate => candidate.Id == id
                && db.SourceSearches.Any(search =>
                    (search.SourceResultId == candidate.SourceResultId
                        || search.Id == db.SourceResults.Where(result => result.Id == candidate.SourceResultId).Select(result => result.SourceSearchId).FirstOrDefault())
                    && visibleScreenings.Any(screening => screening.Id == search.ScreeningRequestId)))
            .Select(candidate => new { candidate.Kind, candidate.BlobPath })
            .SingleOrDefaultAsync(cancellationToken);

        // The folder check is a second barrier on top of the tenant filter of the query.
        if (evidence is null || !EvidenceFolders.Contains(context.RequiredTenantCode, evidence.BlobPath))
        {
            throw NotFound(id);
        }

        var content = await reader.OpenAsync(evidence.BlobPath, cancellationToken) ?? throw NotFound(id);

        Response.Headers["X-Content-Type-Options"] = "nosniff";
        Response.Headers["Content-Security-Policy"] = "sandbox";
        return File(content.Content, EvidenceKinds.ContentType(evidence.Kind), $"{id}.{EvidenceKinds.Extension(evidence.Kind)}");
    }

    private static DomainException NotFound(Guid id) =>
        new(RadarErrors.EvidenceNotFound, $"Evidence {id} does not exist for this tenant.");
}
