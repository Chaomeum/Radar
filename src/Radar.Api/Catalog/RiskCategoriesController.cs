using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Radar.Api.Infrastructure.Security;
using Radar.Api.Tenancy;

namespace Radar.Api.Catalog;

/// <summary>Risk taxonomy used to classify the findings.</summary>
[ApiController]
[ApiVersion(1.0)]
[Route("api/v{version:apiVersion}/risk-categories")]
[Produces("application/json")]
public sealed class RiskCategoriesController(CatalogQueries queries) : ControllerBase
{
    /// <summary>Lists the 14 risk categories (EY risk map) with their terms by language.</summary>
    /// <remarks>Findings carry the code of their category in <c>riskCategory</c>.</remarks>
    /// <param name="cancellationToken">Cancels the operation.</param>
    [HttpGet]
    [Authorize(Policy = RadarPolicies.ReadCatalog)]
    [ProducesResponseType<IReadOnlyList<RiskCategoryView>>(StatusCodes.Status200OK)]
    public Task<IReadOnlyList<RiskCategoryView>> ListAsync(CancellationToken cancellationToken) =>
        queries.ListRiskCategoriesAsync(cancellationToken);
}
