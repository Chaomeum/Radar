using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Radar.Api.Infrastructure.Security;

namespace Radar.Api.Admin;

/// <summary>EY administration of the people who can sign in to the portal.</summary>
[ApiController]
[ApiVersion(1.0)]
[Route("api/v{version:apiVersion}/admin/users")]
[Authorize(Policy = RadarPolicies.ManageTenants)]
[Produces("application/json")]
public sealed class AdminUsersController(UserAdministration administration) : ControllerBase
{
    /// <summary>Lists the portal users.</summary>
    /// <param name="cancellationToken">Cancels the operation.</param>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<UserView>>(StatusCodes.Status200OK)]
    public Task<IReadOnlyList<UserView>> ListAsync(CancellationToken cancellationToken) => administration.ListAsync(cancellationToken);

    /// <summary>Returns a portal user.</summary>
    /// <param name="id">User id.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <response code="404">The user does not exist.</response>
    [HttpGet("{id:guid}")]
    [ProducesResponseType<UserView>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public Task<UserView> GetAsync(Guid id, CancellationToken cancellationToken) => administration.GetAsync(id, cancellationToken);

    /// <summary>Invites a person, who will be able to sign in with their EY account.</summary>
    /// <param name="request">Email, name and role.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <response code="201">User invited.</response>
    /// <response code="400">A value is not valid.</response>
    /// <response code="409">A user with that email already exists.</response>
    [HttpPost]
    [Consumes("application/json")]
    [ProducesResponseType<UserView>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<ActionResult<UserView>> CreateAsync([FromBody] CreateUserRequest request, CancellationToken cancellationToken)
    {
        var user = await administration.CreateAsync(request, cancellationToken);
        return Created(AdminPaths.User(user.Id, RouteData.Values["version"]?.ToString()), user);
    }

    /// <summary>Changes the name, role or access of a user.</summary>
    /// <param name="id">User id.</param>
    /// <param name="request">What changes; a field you omit keeps its value.</param>
    /// <param name="ifMatch">Optional ETag from a previous read; when it no longer matches, nothing changes and the answer is 412.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <response code="400">A value is not valid or you tried to remove your own access.</response>
    /// <response code="404">The user does not exist.</response>
    /// <response code="412">If-Match was sent and the resource changed since it was read.</response>
    [HttpPatch("{id:guid}")]
    [Consumes("application/json")]
    [ProducesResponseType<UserView>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status412PreconditionFailed, "application/problem+json")]
    public Task<UserView> UpdateAsync(Guid id, [FromBody] UpdateUserRequest request, [FromHeader(Name = "If-Match")] string? ifMatch, CancellationToken cancellationToken)
    {
        var current = Guid.TryParse(User.FindFirst(PortalRoles.PortalUserClaim)?.Value, out var currentId) ? currentId : Guid.Empty;
        return administration.UpdateAsync(id, request, current, ifMatch, cancellationToken);
    }
}
