using System.Linq.Expressions;
using System.Text.Json;
using FvIntegrityAi.Chassis.Pagination;
using FvIntegrityAi.Chassis.Persistence;
using Microsoft.EntityFrameworkCore;
using Radar.Api.Infrastructure.Persistence;

namespace Radar.Api.Admin;

/// <summary>
/// Reads the inbox of every tenant for EY. Unlike <c>NotificationService</c> it is not limited to one tenant, so it
/// ignores the global filter and is only for administrators. Inactive tenants are left out: nobody can act for them.
/// </summary>
public sealed class NotificationAdministration(RadarDbContext db, PageRequestFactory pages)
{
    private static readonly SortPolicy Sorting = new(["createdAt"], new SortOrder("createdAt", SortDirection.Desc));

    private static readonly Dictionary<string, Expression<Func<PortalNotification, object>>> SortMap = new(StringComparer.Ordinal)
    {
        ["createdAt"] = notification => notification.CreatedAt,
    };

    /// <summary>Lists the inbox (not archived) notifications of every active tenant, the latest first.</summary>
    public async Task<Page<AdminNotificationView>> ListAsync(PageCriteria criteria, Guid? tenantId, bool? unread, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(criteria);
        var request = pages.ToPageRequest(criteria, Sorting);
        var query = db.Notifications.IgnoreQueryFilters().AsNoTracking()
            .Where(notification => notification.ArchivedAt == null && db.Tenants.Any(tenant => tenant.Id == notification.TenantId && tenant.IsActive));
        if (tenantId is { } onlyTenant)
        {
            query = query.Where(notification => notification.TenantId == onlyTenant);
        }

        if (unread is { } onlyUnread)
        {
            query = onlyUnread ? query.Where(notification => notification.ReadAt == null) : query.Where(notification => notification.ReadAt != null);
        }

        var page = await query.ToPageAsync(request, SortMap, notification => notification.Id, cancellationToken);
        var tenantIds = page.Content.Select(notification => notification.TenantId).Distinct().ToList();
        var tenants = await db.Tenants.AsNoTracking()
            .Where(tenant => tenantIds.Contains(tenant.Id))
            .ToDictionaryAsync(tenant => tenant.Id, tenant => (tenant.Code, tenant.Name), cancellationToken);
        return page.Map(notification =>
        {
            var (code, name) = tenants[notification.TenantId];
            return new AdminNotificationView(
                notification.Id,
                notification.TenantId,
                code,
                name,
                notification.NotificationType,
                JsonSerializer.Deserialize<JsonElement>(notification.Payload),
                notification.Link,
                notification.CreatedAt,
                notification.ReadAt);
        });
    }

    /// <summary>How many inbox (not archived) notifications each active tenant has unread, by tenant name; tenants with none are left out.</summary>
    public async Task<IReadOnlyList<TenantUnreadCountView>> UnreadCountsAsync(CancellationToken cancellationToken)
    {
        var counts = await db.Notifications.IgnoreQueryFilters().AsNoTracking()
            .Where(notification => notification.ReadAt == null && notification.ArchivedAt == null)
            .GroupBy(notification => notification.TenantId)
            .Select(group => new { TenantId = group.Key, Count = group.Count() })
            .ToListAsync(cancellationToken);
        var tenantIds = counts.Select(count => count.TenantId).ToList();
        var tenants = await db.Tenants.AsNoTracking()
            .Where(tenant => tenant.IsActive && tenantIds.Contains(tenant.Id))
            .ToDictionaryAsync(tenant => tenant.Id, tenant => (tenant.Code, tenant.Name), cancellationToken);
        return counts
            .Where(count => tenants.ContainsKey(count.TenantId))
            .Select(count => new TenantUnreadCountView(count.TenantId, tenants[count.TenantId].Code, tenants[count.TenantId].Name, count.Count))
            .OrderBy(count => count.TenantName, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(count => count.TenantCode, StringComparer.Ordinal)
            .ToList();
    }
}
