using Asp.Versioning;
using FvIntegrityAi.Chassis.Pagination;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Radar.Api.Infrastructure.Security;
using Radar.Api.Tenancy;

namespace Radar.Api.Monitoring;

/// <summary>The inbox of a client (tenant): what monitoring found, read or unread, and its archive.</summary>
[ApiController]
[ApiVersion(1.0)]
[Route("api/v{version:apiVersion}/notifications")]
[TenantScoped]
[Produces("application/json")]
public sealed class NotificationsController(NotificationService service) : ControllerBase
{
    /// <summary>Lists the notifications of the inbox (archived ones excluded), the latest first.</summary>
    /// <param name="criteria">Page (from 0), size and sort (createdAt).</param>
    /// <param name="unread">true: only the unread ones; false: only the read ones.</param>
    /// <param name="archived">true: only the archived ones instead of the inbox.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    [HttpGet]
    [Authorize(Policy = RadarPolicies.ReadScreenings)]
    [ProducesResponseType<PageResponse<NotificationView>>(StatusCodes.Status200OK)]
    public async Task<PageResponse<NotificationView>> ListAsync([FromQuery] PageCriteria criteria, [FromQuery] bool? unread, [FromQuery] bool archived, CancellationToken cancellationToken) =>
        PageResponse<NotificationView>.From(await service.ListAsync(criteria, unread, archived, cancellationToken));

    /// <summary>Traceability of the emails of monitoring: when each one was sent, to whom, its status, subject, run and attachment.</summary>
    /// <param name="criteria">Page (from 0), size and sort (createdAt).</param>
    /// <param name="from">Only the emails created at or after this instant (UTC).</param>
    /// <param name="to">Only the emails created before this instant (UTC).</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    [HttpGet("deliveries")]
    [Authorize(Policy = RadarPolicies.ReadScreenings)]
    [ProducesResponseType<PageResponse<DeliveryView>>(StatusCodes.Status200OK)]
    public async Task<PageResponse<DeliveryView>> ListDeliveriesAsync([FromQuery] PageCriteria criteria, [FromQuery] DateTimeOffset? from, [FromQuery] DateTimeOffset? to, CancellationToken cancellationToken) =>
        PageResponse<DeliveryView>.From(await service.ListDeliveriesAsync(criteria, from, to, cancellationToken));

    /// <summary>How many notifications of the inbox (archived ones excluded) are unread.</summary>
    /// <param name="cancellationToken">Cancels the operation.</param>
    [HttpGet("unread-count")]
    [Authorize(Policy = RadarPolicies.ReadScreenings)]
    [ProducesResponseType<UnreadCountView>(StatusCodes.Status200OK)]
    public Task<UnreadCountView> UnreadCountAsync(CancellationToken cancellationToken) => service.UnreadCountAsync(cancellationToken);

    /// <summary>Marks a notification as read; it is idempotent.</summary>
    /// <param name="id">Notification id.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <response code="404">It does not exist for this tenant.</response>
    [HttpPost("{id:guid}/read")]
    [Authorize(Policy = RadarPolicies.ReadScreenings)]
    [ProducesResponseType<NotificationView>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public Task<NotificationView> MarkReadAsync(Guid id, CancellationToken cancellationToken) => service.MarkReadAsync(id, cancellationToken);

    /// <summary>Marks every unread notification of the inbox (archived ones excluded) as read.</summary>
    /// <param name="cancellationToken">Cancels the operation.</param>
    [HttpPost("read-all")]
    [Authorize(Policy = RadarPolicies.ReadScreenings)]
    [ProducesResponseType<MarkedReadView>(StatusCodes.Status200OK)]
    public Task<MarkedReadView> MarkAllReadAsync(CancellationToken cancellationToken) => service.MarkAllReadAsync(cancellationToken);

    /// <summary>Archives a notification for the whole client and marks it as read; it is idempotent.</summary>
    /// <param name="id">Notification id.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <response code="404">It does not exist for this tenant.</response>
    [HttpPost("{id:guid}/archive")]
    [Authorize(Policy = RadarPolicies.ReadScreenings)]
    [ProducesResponseType<NotificationView>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public Task<NotificationView> ArchiveAsync(Guid id, CancellationToken cancellationToken) => service.ArchiveAsync(id, cancellationToken);

    /// <summary>Returns an archived notification to the inbox; its read state does not change. It is idempotent.</summary>
    /// <param name="id">Notification id.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <response code="404">It does not exist for this tenant.</response>
    [HttpPost("{id:guid}/unarchive")]
    [Authorize(Policy = RadarPolicies.ReadScreenings)]
    [ProducesResponseType<NotificationView>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public Task<NotificationView> UnarchiveAsync(Guid id, CancellationToken cancellationToken) => service.UnarchiveAsync(id, cancellationToken);
}
