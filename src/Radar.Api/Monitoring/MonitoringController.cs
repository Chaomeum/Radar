using Asp.Versioning;
using FvIntegrityAi.Chassis.Pagination;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Radar.Api.Domain.Monitoring;
using Radar.Api.Email;
using Radar.Api.Infrastructure.RateLimiting;
using Radar.Api.Infrastructure.Security;
using Radar.Api.Tenancy;

namespace Radar.Api.Monitoring;

/// <summary>Periodic screening of the suppliers of a client (tenant): its schedule, the runs and what each one found.</summary>
[ApiController]
[ApiVersion(1.0)]
[Route("api/v{version:apiVersion}/monitoring")]
[TenantScoped]
[Produces("application/json")]
public sealed class MonitoringController(MonitoringSettingsService settings, MonitoringScheduleService schedules, MonitoringService runs, EmailTestService emailTest) : ControllerBase
{
    /// <summary>Returns the settings; a disabled schedule while the client never saved any.</summary>
    /// <param name="cancellationToken">Cancels the operation.</param>
    [HttpGet("settings")]
    [Authorize(Policy = RadarPolicies.ReadScreenings)]
    [ProducesResponseType<MonitoringSettingsView>(StatusCodes.Status200OK)]
    public Task<MonitoringSettingsView> GetSettingsAsync(CancellationToken cancellationToken) => settings.GetAsync(cancellationToken);

    /// <summary>Replaces the settings. The calling application becomes the one whose sources and webhook the runs use.</summary>
    /// <param name="request">The schedule and the notification preferences.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <response code="400">A field is invalid.</response>
    [HttpPut("settings")]
    [Authorize(Policy = RadarPolicies.CreateScreenings)]
    [Consumes("application/json")]
    [ProducesResponseType<MonitoringSettingsView>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public Task<MonitoringSettingsView> PutSettingsAsync([FromBody] MonitoringSettingsRequest request, CancellationToken cancellationToken) =>
        settings.PutAsync(request, cancellationToken);

    /// <summary>Sends a test email now to the first address of the settings, or else to the caller, to check the email configuration.</summary>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <remarks>It answers 200 also when the email could not be sent; <c>succeeded</c> and <c>issue</c> say why (never a secret).</remarks>
    [HttpPost("email-test")]
    [Authorize(Policy = RadarPolicies.CreateScreenings)]
    [ProducesResponseType<EmailTestResult>(StatusCodes.Status200OK)]
    public Task<EmailTestResult> SendTestEmailAsync(CancellationToken cancellationToken) => emailTest.SendAsync(cancellationToken);

    /// <summary>Screens every active supplier now, as a scheduled run would.</summary>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <response code="409">A run is still in progress.</response>
    /// <response code="429">A run was started by hand a moment ago (MONITORING_RUN_TOO_SOON), or the tenant reached its limit of screenings a minute (RATE_LIMITED; retry after Retry-After).</response>
    [HttpPost("runs")]
    [Authorize(Policy = RadarPolicies.CreateScreenings)]
    [CreatesScreenings]
    [ProducesResponseType<MonitoringRunView>(StatusCodes.Status202Accepted)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
    public async Task<AcceptedResult> RunNowAsync(CancellationToken cancellationToken)
    {
        var run = await runs.RunNowAsync(null, cancellationToken);
        return Accepted($"/api/v{RouteData.Values["version"]}/monitoring/runs/{run.Id}", run);
    }

    /// <summary>Lists the runs, the latest first.</summary>
    /// <param name="criteria">Page (from 0), size and sort (startedAt).</param>
    /// <param name="scheduleId">Only the runs of this schedule.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    [HttpGet("runs")]
    [Authorize(Policy = RadarPolicies.ReadScreenings)]
    [ProducesResponseType<PageResponse<MonitoringRunView>>(StatusCodes.Status200OK)]
    public async Task<PageResponse<MonitoringRunView>> ListRunsAsync([FromQuery] PageCriteria criteria, [FromQuery] Guid? scheduleId, CancellationToken cancellationToken) =>
        PageResponse<MonitoringRunView>.From(await runs.ListAsync(criteria, scheduleId, cancellationToken));

    /// <summary>Returns a run with the counts of what it found.</summary>
    /// <param name="id">Run id.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <response code="404">It does not exist for this tenant.</response>
    [HttpGet("runs/{id:guid}")]
    [Authorize(Policy = RadarPolicies.ReadScreenings)]
    [ProducesResponseType<MonitoringRunView>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public Task<MonitoringRunView> GetRunAsync(Guid id, CancellationToken cancellationToken) => runs.GetAsync(id, cancellationToken);

    /// <summary>Lists what changed for each supplier of a run.</summary>
    /// <param name="id">Run id.</param>
    /// <param name="criteria">Page (from 0), size and sort (supplierName or kind).</param>
    /// <param name="kind">Only suppliers with this kind of change.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <response code="404">The run does not exist for this tenant.</response>
    [HttpGet("runs/{id:guid}/changes")]
    [Authorize(Policy = RadarPolicies.ReadScreenings)]
    [ProducesResponseType<PageResponse<SupplierChangeView>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<PageResponse<SupplierChangeView>> ListChangesAsync(Guid id, [FromQuery] PageCriteria criteria, [FromQuery] SupplierChangeKind? kind, CancellationToken cancellationToken) =>
        PageResponse<SupplierChangeView>.From(await runs.ListChangesAsync(id, criteria, kind, cancellationToken));

    /// <summary>Lists the schedules of the client, the default one first.</summary>
    /// <param name="criteria">Page (from 0), size and sort (name, nextRunAt or lastRunAt).</param>
    /// <param name="q">Text to look for in the name.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    [HttpGet("schedules")]
    [Authorize(Policy = RadarPolicies.ReadScreenings)]
    [ProducesResponseType<PageResponse<MonitoringScheduleView>>(StatusCodes.Status200OK)]
    public async Task<PageResponse<MonitoringScheduleView>> ListSchedulesAsync([FromQuery] PageCriteria criteria, [FromQuery] string? q, CancellationToken cancellationToken) =>
        PageResponse<MonitoringScheduleView>.From(await schedules.ListAsync(criteria, q, cancellationToken));

    /// <summary>Counts the suppliers a scope would include, without saving anything.</summary>
    /// <param name="all">true (default when no filter is given): every active supplier.</param>
    /// <param name="thirdPartyTypes">Kinds of third party.</param>
    /// <param name="sectors">Sectors of the catalogue.</param>
    /// <param name="countries">ISO 3166-1 alpha-2 codes.</param>
    /// <param name="riskLevels">Current risk levels.</param>
    /// <param name="personTypes">Company or Person.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <response code="400">A filter value is invalid.</response>
    [HttpGet("schedules/preview")]
    [Authorize(Policy = RadarPolicies.ReadScreenings)]
    [ProducesResponseType<MonitoringScopePreview>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public Task<MonitoringScopePreview> PreviewScopeAsync(
        [FromQuery] bool? all,
        [FromQuery] string[]? thirdPartyTypes,
        [FromQuery] string[]? sectors,
        [FromQuery] string[]? countries,
        [FromQuery] string[]? riskLevels,
        [FromQuery] string[]? personTypes,
        CancellationToken cancellationToken) =>
        schedules.PreviewAsync(new MonitoringScope(all ?? false, thirdPartyTypes, sectors, countries, riskLevels, personTypes), cancellationToken);

    /// <summary>Creates a schedule.</summary>
    /// <param name="request">Name, frequency, scope and notification preferences.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <response code="400">A field is invalid.</response>
    /// <response code="409">The name is taken or the client reached the limit of schedules.</response>
    [HttpPost("schedules")]
    [Authorize(Policy = RadarPolicies.CreateScreenings)]
    [Consumes("application/json")]
    [ProducesResponseType<MonitoringScheduleView>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<CreatedResult> CreateScheduleAsync([FromBody] MonitoringScheduleRequest request, CancellationToken cancellationToken)
    {
        var view = await schedules.CreateAsync(request, cancellationToken);
        return Created($"/api/v{RouteData.Values["version"]}/monitoring/schedules/{view.Id}", view);
    }

    /// <summary>Returns a schedule.</summary>
    /// <param name="id">Schedule id.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <response code="404">It does not exist for this tenant.</response>
    [HttpGet("schedules/{id:guid}")]
    [Authorize(Policy = RadarPolicies.ReadScreenings)]
    [ProducesResponseType<MonitoringScheduleView>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public Task<MonitoringScheduleView> GetScheduleAsync(Guid id, CancellationToken cancellationToken) => schedules.GetAsync(id, cancellationToken);

    /// <summary>Replaces a schedule. The next run is recomputed when its frequency changes or it is turned on.</summary>
    /// <param name="id">Schedule id.</param>
    /// <param name="request">The new values.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <response code="400">A field is invalid.</response>
    /// <response code="404">It does not exist for this tenant.</response>
    /// <response code="409">The name is taken.</response>
    [HttpPut("schedules/{id:guid}")]
    [Authorize(Policy = RadarPolicies.CreateScreenings)]
    [Consumes("application/json")]
    [ProducesResponseType<MonitoringScheduleView>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public Task<MonitoringScheduleView> ReplaceScheduleAsync(Guid id, [FromBody] MonitoringScheduleRequest request, CancellationToken cancellationToken) =>
        schedules.ReplaceAsync(id, request, cancellationToken);

    /// <summary>Deletes a schedule. Its past runs are kept.</summary>
    /// <param name="id">Schedule id.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <response code="404">It does not exist for this tenant.</response>
    /// <response code="409">A run of the schedule is still in progress.</response>
    [HttpDelete("schedules/{id:guid}")]
    [Authorize(Policy = RadarPolicies.CreateScreenings)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<NoContentResult> DeleteScheduleAsync(Guid id, CancellationToken cancellationToken)
    {
        await schedules.DeleteAsync(id, cancellationToken);
        return NoContent();
    }

    /// <summary>Reviews now the suppliers in the scope of a schedule. It does not move the next scheduled review.</summary>
    /// <param name="id">Schedule id.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <response code="404">It does not exist for this tenant.</response>
    /// <response code="409">A run is still in progress.</response>
    /// <response code="429">A run of this schedule was started by hand a moment ago (MONITORING_RUN_TOO_SOON), or the tenant reached its limit of screenings a minute (RATE_LIMITED; retry after Retry-After).</response>
    [HttpPost("schedules/{id:guid}/run")]
    [Authorize(Policy = RadarPolicies.CreateScreenings)]
    [CreatesScreenings]
    [ProducesResponseType<MonitoringRunView>(StatusCodes.Status202Accepted)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
    public async Task<AcceptedResult> RunScheduleAsync(Guid id, CancellationToken cancellationToken)
    {
        var run = await runs.RunNowAsync(id, cancellationToken);
        return Accepted($"/api/v{RouteData.Values["version"]}/monitoring/runs/{run.Id}", run);
    }
}
