using Asp.Versioning;
using FvIntegrityAi.Chassis.Pagination;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Radar.Api.Infrastructure.Security;

namespace Radar.Api.Admin;

/// <summary>EY administration: the inbox of every client (tenant) at once, so EY staff follows them without switching.</summary>
/// <remarks>Read state stays shared per tenant (ADR 0006): mark a notification read with <c>POST /notifications/{id}/read</c> and the tenant in <c>X-Radar-Tenant</c>.</remarks>
[ApiController]
[ApiVersion(1.0)]
[Route("api/v{version:apiVersion}/admin/notifications")]
[Authorize(Policy = RadarPolicies.ManageTenants)]
[Produces("application/json")]
public sealed class AdminNotificationsController(NotificationAdministration administration) : ControllerBase
{
    /// <summary>Lists the inbox (not archived) notifications of every active tenant, the latest first, each with its tenant.</summary>
    /// <param name="criteria">Page (from 0), size and sort (createdAt).</param>
    /// <param name="tenantId">Only those of this tenant.</param>
    /// <param name="unread">true: only the unread ones; false: only the read ones.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    [HttpGet]
    [ProducesResponseType<PageResponse<AdminNotificationView>>(StatusCodes.Status200OK)]
    public async Task<PageResponse<AdminNotificationView>> ListAsync(
        [FromQuery] PageCriteria criteria,
        [FromQuery] Guid? tenantId,
        [FromQuery] bool? unread,
        CancellationToken cancellationToken)
    {
        var page = await administration.ListAsync(criteria, tenantId, unread, cancellationToken);
        return PageResponse<AdminNotificationView>.From(page);
    }

    /// <summary>How many inbox (not archived) notifications each active tenant has unread; tenants with none are left out.</summary>
    /// <param name="cancellationToken">Cancels the operation.</param>
    [HttpGet("unread-counts")]
    [ProducesResponseType<IReadOnlyList<TenantUnreadCountView>>(StatusCodes.Status200OK)]
    public Task<IReadOnlyList<TenantUnreadCountView>> UnreadCountsAsync(CancellationToken cancellationToken) =>
        administration.UnreadCountsAsync(cancellationToken);
}
