using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Radar.Api.Infrastructure.Persistence;
using Radar.Api.Infrastructure.Security;

namespace Radar.Api.Admin;

/// <summary>Master list of the applications that can be connected to Radar.</summary>
[ApiController]
[ApiVersion(1.0)]
[Route("api/v{version:apiVersion}/admin/application-catalog")]
[Authorize(Policy = RadarPolicies.ManageTenants)]
[Produces("application/json")]
public sealed class ApplicationCatalogController(RadarDbContext db) : ControllerBase
{
    /// <summary>Lists the active applications of the catalog, ordered by name.</summary>
    /// <param name="cancellationToken">Cancels the operation.</param>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<ApplicationCatalogItem>>(StatusCodes.Status200OK)]
    public async Task<IReadOnlyList<ApplicationCatalogItem>> ListAsync(CancellationToken cancellationToken) =>
        await db.ApplicationCatalog.AsNoTracking()
            .Where(e => e.IsActive)
            .OrderBy(e => e.Name)
            .Select(e => new ApplicationCatalogItem(e.Code, e.Name, e.Description))
            .ToListAsync(cancellationToken);
}
