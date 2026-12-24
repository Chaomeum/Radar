using Asp.Versioning;
using FvIntegrityAi.Chassis.Pagination;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Radar.Api.Domain.Screening;
using Radar.Api.Infrastructure.Persistence;
using Radar.Api.Infrastructure.Security;

namespace Radar.Api.Admin;

/// <summary>EY administration: history of the screenings that every application ran for every tenant.</summary>
[ApiController]
[ApiVersion(1.0)]
[Route("api/v{version:apiVersion}/admin/executions")]
[Authorize(Policy = RadarPolicies.ManageTenants)]
[Produces("application/json")]
public sealed class AdminExecutionsController(ExecutionAdministration administration) : ControllerBase
{
    /// <summary>The call log of an execution: every attempt each source made against its external service.</summary>
    /// <remarks>Empty when the capture is off (<c>Radar:Diagnostics:CaptureCalls</c>) or the log was purged after its retention.</remarks>
    /// <response code="404">The execution does not exist.</response>
    /// <param name="id">Screening id.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    [HttpGet("{id:guid}/calls")]
    [ProducesResponseType<IReadOnlyList<SourceCallView>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<ActionResult<IReadOnlyList<SourceCallView>>> CallsAsync(Guid id, CancellationToken cancellationToken)
    {
        var calls = await administration.CallsAsync(id, cancellationToken);
        return calls is null ? NotFound() : Ok(calls);
    }

    /// <summary>Lists the executions (screenings) of all applications and tenants, from newest to oldest.</summary>
    /// <remarks>Use it to find out which application and tenant each search came from and how it ended.</remarks>
    /// <param name="criteria">Page (from 0), size and order (requestedAt, completedAt or status).</param>
    /// <param name="application">Only those of this application (its code).</param>
    /// <param name="tenant">Only those of this tenant (its code).</param>
    /// <param name="status">Only those with this status.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    [HttpGet]
    [ProducesResponseType<PageResponse<ExecutionView>>(StatusCodes.Status200OK)]
    public async Task<PageResponse<ExecutionView>> ListAsync(
        [FromQuery] PageCriteria criteria,
        [FromQuery] string? application,
        [FromQuery] string? tenant,
        [FromQuery] ScreeningStatus? status,
        CancellationToken cancellationToken)
    {
        var page = await administration.ListAsync(criteria, new ExecutionFilter(application, tenant, status), cancellationToken);
        return PageResponse<ExecutionView>.From(page);
    }
}
