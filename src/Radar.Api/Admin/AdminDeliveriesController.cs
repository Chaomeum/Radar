using Asp.Versioning;
using FvIntegrityAi.Chassis.Pagination;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Radar.Api.Infrastructure.Persistence;
using Radar.Api.Infrastructure.Security;

namespace Radar.Api.Admin;

/// <summary>EY administration: webhooks that did not reach their application and outbox messages that were parked.</summary>
[ApiController]
[ApiVersion(1.0)]
[Route("api/v{version:apiVersion}/admin")]
[Authorize(Policy = RadarPolicies.ManageTenants)]
[Produces("application/json")]
public sealed class AdminDeliveriesController(DeliveryAdministration administration) : ControllerBase
{
    /// <summary>Lists the webhook deliveries, by default the failed ones, from newest to oldest.</summary>
    /// <param name="criteria">Page (from 0), size and order (createdAt or attempts).</param>
    /// <param name="application">Only those of this application (its code).</param>
    /// <param name="status">Status: Failed (default), Pending or Delivered.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    [HttpGet("webhook-deliveries")]
    [ProducesResponseType<PageResponse<WebhookDeliveryView>>(StatusCodes.Status200OK)]
    public async Task<PageResponse<WebhookDeliveryView>> ListDeliveriesAsync(
        [FromQuery] PageCriteria criteria,
        [FromQuery] string? application,
        [FromQuery] WebhookStatus? status,
        CancellationToken cancellationToken)
    {
        var page = await administration.ListDeliveriesAsync(criteria, application, status, cancellationToken);
        return PageResponse<WebhookDeliveryView>.From(page);
    }

    /// <summary>Puts a failed delivery back in the queue, with its attempts reset to zero.</summary>
    /// <param name="id">Delivery id.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    [HttpPost("webhook-deliveries/{id:guid}/replay")]
    [ProducesResponseType(StatusCodes.Status202Accepted)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> ReplayDeliveryAsync(Guid id, CancellationToken cancellationToken)
    {
        await administration.ReplayDeliveryAsync(id, cancellationToken);
        return Accepted();
    }

    /// <summary>Lists the outbox messages that Radar parked after failing several times to publish them.</summary>
    /// <remarks>Each one is a search that will not run while it stays parked.</remarks>
    /// <param name="criteria">Page (from 0), size and order (createdAt or parkedAt).</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    [HttpGet("outbox")]
    [ProducesResponseType<PageResponse<OutboxMessageView>>(StatusCodes.Status200OK)]
    public async Task<PageResponse<OutboxMessageView>> ListParkedAsync([FromQuery] PageCriteria criteria, CancellationToken cancellationToken)
    {
        var page = await administration.ListParkedAsync(criteria, cancellationToken);
        return PageResponse<OutboxMessageView>.From(page);
    }

    /// <summary>Returns a parked message to the queue so the relay publishes it again.</summary>
    /// <param name="id">Message id.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    [HttpPost("outbox/{id:guid}/replay")]
    [ProducesResponseType(StatusCodes.Status202Accepted)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> ReplayParkedAsync(Guid id, CancellationToken cancellationToken)
    {
        await administration.ReplayParkedAsync(id, cancellationToken);
        return Accepted();
    }
}
