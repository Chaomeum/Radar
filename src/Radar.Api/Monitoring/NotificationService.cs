using System.Linq.Expressions;
using System.Text.Json;
using FvIntegrityAi.Chassis.Errors;
using FvIntegrityAi.Chassis.Pagination;
using FvIntegrityAi.Chassis.Persistence;
using Microsoft.EntityFrameworkCore;
using Radar.Api.Infrastructure.Persistence;

namespace Radar.Api.Monitoring;

/// <summary>The inbox of the current tenant. The global filter of <see cref="RadarDbContext"/> hides the notifications of the other tenants.</summary>
public sealed class NotificationService(RadarDbContext db, PageRequestFactory pages, TimeProvider clock)
{
    private static readonly SortPolicy Sorting = new(["createdAt"], new SortOrder("createdAt", SortDirection.Desc));

    private static readonly Dictionary<string, Expression<Func<PortalNotification, object>>> SortMap = new(StringComparer.Ordinal)
    {
        ["createdAt"] = notification => notification.CreatedAt,
    };

    private static readonly Dictionary<string, Expression<Func<EmailDelivery, object>>> DeliverySortMap = new(StringComparer.Ordinal)
    {
        ["createdAt"] = delivery => delivery.CreatedAt,
    };

    /// <summary>Lists the notifications of the inbox, or only the archived ones, the latest first.</summary>
    public async Task<Page<NotificationView>> ListAsync(PageCriteria criteria, bool? unread, bool archived, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(criteria);
        var request = pages.ToPageRequest(criteria, Sorting);
        var query = archived
            ? db.Notifications.AsNoTracking().Where(notification => notification.ArchivedAt != null)
            : db.Notifications.AsNoTracking().Where(notification => notification.ArchivedAt == null);
        if (unread is { } onlyUnread)
        {
            query = onlyUnread ? query.Where(notification => notification.ReadAt == null) : query.Where(notification => notification.ReadAt != null);
        }

        var page = await query.ToPageAsync(request, SortMap, notification => notification.Id, cancellationToken);
        return page.Map(View);
    }

    /// <summary>Lists the emails sent (or being sent) to the tenant, the latest first; the bodies and the attachment bytes are not returned.</summary>
    public async Task<Page<DeliveryView>> ListDeliveriesAsync(PageCriteria criteria, DateTimeOffset? from, DateTimeOffset? to, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(criteria);
        var request = pages.ToPageRequest(criteria, Sorting);
        var query = db.EmailDeliveries.AsNoTracking();
        if (from is { } start)
        {
            query = query.Where(delivery => delivery.CreatedAt >= start);
        }

        if (to is { } end)
        {
            query = query.Where(delivery => delivery.CreatedAt < end);
        }

        var page = await query.ToPageAsync(request, DeliverySortMap, delivery => delivery.Id, cancellationToken);
        return page.Map(delivery => new DeliveryView(delivery.Id, delivery.CreatedAt, delivery.SentAt, delivery.Recipient, delivery.Channel, delivery.Status.ToString(), delivery.Subject, delivery.MonitoringRunId, delivery.AttachmentName, delivery.Attempts));
    }

    /// <summary>How many notifications of the inbox (not archived) are unread.</summary>
    public async Task<UnreadCountView> UnreadCountAsync(CancellationToken cancellationToken) =>
        new(await db.Notifications.CountAsync(notification => notification.ReadAt == null && notification.ArchivedAt == null, cancellationToken));

    /// <summary>Marks a notification as read; it is idempotent.</summary>
    public async Task<NotificationView> MarkReadAsync(Guid id, CancellationToken cancellationToken)
    {
        var notification = await FindAsync(id, cancellationToken);
        if (notification.ReadAt is null)
        {
            notification.ReadAt = clock.GetUtcNow();
            await db.SaveChangesAsync(cancellationToken);
        }

        return View(notification);
    }

    /// <summary>Marks every unread notification of the inbox (not archived) as read.</summary>
    public async Task<MarkedReadView> MarkAllReadAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var updated = await db.Notifications.Where(notification => notification.ReadAt == null && notification.ArchivedAt == null)
            .ExecuteUpdateAsync(set => set.SetProperty(notification => notification.ReadAt, now), cancellationToken);
        return new MarkedReadView(updated);
    }

    /// <summary>Moves a notification out of the inbox and marks it as read; it is idempotent.</summary>
    public async Task<NotificationView> ArchiveAsync(Guid id, CancellationToken cancellationToken)
    {
        var notification = await FindAsync(id, cancellationToken);
        if (notification.ArchivedAt is null || notification.ReadAt is null)
        {
            var now = clock.GetUtcNow();
            notification.ArchivedAt ??= now;
            notification.ReadAt ??= now;
            await db.SaveChangesAsync(cancellationToken);
        }

        return View(notification);
    }

    /// <summary>Returns a notification to the inbox without changing its read state; it is idempotent.</summary>
    public async Task<NotificationView> UnarchiveAsync(Guid id, CancellationToken cancellationToken)
    {
        var notification = await FindAsync(id, cancellationToken);
        if (notification.ArchivedAt is not null)
        {
            notification.ArchivedAt = null;
            await db.SaveChangesAsync(cancellationToken);
        }

        return View(notification);
    }

    private async Task<PortalNotification> FindAsync(Guid id, CancellationToken cancellationToken) =>
        await db.Notifications.SingleOrDefaultAsync(candidate => candidate.Id == id, cancellationToken)
            ?? throw new DomainException(RadarErrors.NotificationNotFound, $"Notification {id} not found.");

    private static NotificationView View(PortalNotification notification) =>
        new(notification.Id, notification.NotificationType, JsonSerializer.Deserialize<JsonElement>(notification.Payload), notification.Link, notification.CreatedAt, notification.ReadAt, notification.ArchivedAt);
}
