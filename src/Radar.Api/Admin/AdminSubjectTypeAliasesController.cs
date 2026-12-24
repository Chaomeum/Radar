using Asp.Versioning;
using FvIntegrityAi.Chassis.Pagination;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Radar.Api.Infrastructure.Security;
using Radar.Contracts;

namespace Radar.Api.Admin;

/// <summary>EY administration of the aliases integrators may send as the subject type, mapped to Company or Person.</summary>
[ApiController]
[ApiVersion(1.0)]
[Route("api/v{version:apiVersion}/admin/subject-type-aliases")]
[Authorize(Policy = RadarPolicies.ManageTenants)]
[Produces("application/json")]
public sealed class AdminSubjectTypeAliasesController(SubjectTypeAliasAdministration administration) : ControllerBase
{
    /// <summary>Lists the aliases.</summary>
    /// <param name="criteria">Page (from 0), size and order (alias, type or createdAt).</param>
    /// <param name="type">Only the aliases of this subject type (Company or Person).</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    [HttpGet]
    [ProducesResponseType<PageResponse<SubjectTypeAliasView>>(StatusCodes.Status200OK)]
    public async Task<PageResponse<SubjectTypeAliasView>> ListAsync([FromQuery] PageCriteria criteria, [FromQuery] SubjectType? type, CancellationToken cancellationToken)
    {
        var page = await administration.ListAsync(criteria, type, cancellationToken);
        return PageResponse<SubjectTypeAliasView>.From(page);
    }

    /// <summary>Registers an alias.</summary>
    /// <remarks>
    /// Radar always accepts <c>Company</c> and <c>Person</c> (any case). A registered alias is accepted in the <c>type</c> of request bodies
    /// and translated at once; values are compared without diacritics, case, spaces or punctuation, so <c>Legal Entity</c> and
    /// <c>PERSONA_JURIDICA</c> are the same alias. Responses always carry the canonical <c>Company</c> or <c>Person</c>.
    /// </remarks>
    /// <param name="request">The alias and the type it stands for.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <response code="201">Alias registered.</response>
    /// <response code="400">The alias is blank, longer than 100 characters, has no letters or digits, is Company or Person, or the type is missing (SUBJECT_TYPE_ALIAS_INVALID).</response>
    /// <response code="409">Another alias already covers that value (SUBJECT_TYPE_ALIAS_EXISTS); the detail names it.</response>
    [HttpPost]
    [Consumes("application/json")]
    [ProducesResponseType<SubjectTypeAliasView>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<ActionResult<SubjectTypeAliasView>> CreateAsync([FromBody] SubjectTypeAliasRequest request, CancellationToken cancellationToken)
    {
        var alias = await administration.CreateAsync(request, cancellationToken);
        return Created(AdminPaths.SubjectTypeAlias(alias.Id, RouteData.Values["version"]?.ToString()), alias);
    }

    /// <summary>Replaces an alias.</summary>
    /// <param name="id">Alias id.</param>
    /// <param name="request">The alias and the type it stands for.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <response code="400">A value is not valid (SUBJECT_TYPE_ALIAS_INVALID).</response>
    /// <response code="404">The alias does not exist (SUBJECT_TYPE_ALIAS_NOT_FOUND).</response>
    /// <response code="409">Another alias already covers that value (SUBJECT_TYPE_ALIAS_EXISTS).</response>
    [HttpPut("{id:guid}")]
    [Consumes("application/json")]
    [ProducesResponseType<SubjectTypeAliasView>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public Task<SubjectTypeAliasView> UpdateAsync(Guid id, [FromBody] SubjectTypeAliasRequest request, CancellationToken cancellationToken) =>
        administration.UpdateAsync(id, request, cancellationToken);

    /// <summary>Deletes an alias: requests that send it are rejected again with 400.</summary>
    /// <param name="id">Alias id.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <response code="204">Alias deleted.</response>
    /// <response code="404">The alias does not exist (SUBJECT_TYPE_ALIAS_NOT_FOUND).</response>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        await administration.DeleteAsync(id, cancellationToken);
        return NoContent();
    }
}
