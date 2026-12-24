using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Radar.Api.Infrastructure.Security;
using Radar.Api.Tenancy;

namespace Radar.Api.Dashboard;

/// <summary>The home of a client: suppliers, last monitoring run, notifications and findings in one call.</summary>
[ApiController]
[ApiVersion(1.0)]
[Route("api/v{version:apiVersion}/dashboard")]
[TenantScoped]
[Produces("application/json")]
public sealed class DashboardController(DashboardService dashboard) : ControllerBase
{
    /// <summary>Returns the summary of the client of the request.</summary>
    /// <param name="cancellationToken">Cancels the operation.</param>
    [HttpGet]
    [Authorize(Policy = RadarPolicies.ReadScreenings)]
    [ProducesResponseType<DashboardView>(StatusCodes.Status200OK)]
    public Task<DashboardView> GetAsync(CancellationToken cancellationToken) => dashboard.GetAsync(cancellationToken);
}
