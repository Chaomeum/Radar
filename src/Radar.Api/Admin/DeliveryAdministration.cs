using System.Linq.Expressions;
using FvIntegrityAi.Chassis.Errors;
using FvIntegrityAi.Chassis.Pagination;
using FvIntegrityAi.Chassis.Persistence;
using Microsoft.EntityFrameworkCore;
using Radar.Api.Infrastructure.Persistence;

namespace Radar.Api.Admin;

/// <summary>
/// What an administrator needs to follow the asynchronous delivery: the webhooks that failed and the outbox messages
/// that were parked, with a way to replay each one. It ignores the tenant filter: it is only for administrators.
/// </summary>
public sealed class DeliveryAdministration(RadarDbContext db, PageRequestFactory pages, TimeProvider clock)
{
    private static readonly SortPolicy DeliverySorting = new(["createdAt", "attempts"], new SortOrder("createdAt", SortDirection.Desc));

    private static readonly SortPolicy OutboxSorting = new(["createdAt", "parkedAt"], new SortOrder("parkedAt", SortDirection.Desc));

    private static readonly Dictionary<string, Expression<Func<WebhookDelivery, object>>> DeliverySortMap = new(StringComparer.Ordinal)
    {
        ["createdAt"] = delivery => delivery.CreatedAt,
        ["attempts"] = delivery => delivery.Attempts,
    };

    private static readonly Dictionary<string, Expression<Func<OutboxMessage, object>>> OutboxSortMap = new(StringComparer.Ordinal)
    {
        ["createdAt"] = message => message.CreatedAt,
        ["parkedAt"] = message => message.ParkedAt!,
    };

    /// <summary>Lists the webhook deliveries, by default only the failed ones.</summary>
    public async Task<Page<WebhookDeliveryView>> ListDeliveriesAsync(PageCriteria criteria, string? application, WebhookStatus? status, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(criteria);
        var request = pages.ToPageRequest(criteria, DeliverySorting);
        var wanted = status ?? WebhookStatus.Failed;
        var query = db.WebhookDeliveries.IgnoreQueryFilters().AsNoTracking().Where(delivery => delivery.Status == wanted);
        if (!string.IsNullOrWhiteSpace(application))
        {
            var code = application.Trim();
            query = query.Where(delivery => db.Applications.Any(candidate => candidate.Id == delivery.ApplicationId && candidate.Code == code));
        }

        var page = await query.ToPageAsync(request, DeliverySortMap, delivery => delivery.Id, cancellationToken);
        var applications = await db.Applications.AsNoTracking().ToDictionaryAsync(candidate => candidate.Id, candidate => candidate.Code, cancellationToken);
        var tenants = await db.Tenants.AsNoTracking().ToDictionaryAsync(tenant => tenant.Id, tenant => tenant.Code, cancellationToken);
        return page.Map(delivery => new WebhookDeliveryView(
            delivery.Id,
            applications.GetValueOrDefault(delivery.ApplicationId, string.Empty),
            tenants.GetValueOrDefault(delivery.TenantId, string.Empty),
            delivery.ScreeningRequestId,
            delivery.EventType,
            delivery.Status,
            delivery.Attempts,
            delivery.LastStatusCode,
            delivery.LastError,
            delivery.NextAttemptAt,
            delivery.CreatedAt,
            delivery.DeliveredAt));
    }

    /// <summary>Puts a failed delivery back in the queue with its attempts reset.</summary>
    public async Task ReplayDeliveryAsync(Guid id, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var replayed = await db.WebhookDeliveries.IgnoreQueryFilters()
            .Where(delivery => delivery.Id == id && delivery.Status == WebhookStatus.Failed)
            .ExecuteUpdateAsync(
                set => set
                    .SetProperty(delivery => delivery.Status, WebhookStatus.Pending)
                    .SetProperty(delivery => delivery.Attempts, 0)
                    .SetProperty(delivery => delivery.LastError, (string?)null)
                    .SetProperty(delivery => delivery.NextAttemptAt, now),
                cancellationToken);
        if (replayed == 0)
        {
            var exists = await db.WebhookDeliveries.IgnoreQueryFilters().AnyAsync(delivery => delivery.Id == id, cancellationToken);
            throw exists
                ? CommonExceptions.InvalidField("id", "Only a delivery in Failed status can be retried.")
                : new DomainException(RadarErrors.DeliveryNotFound, "That delivery does not exist.");
        }
    }

    /// <summary>Lists the outbox messages the relay parked.</summary>
    public async Task<Page<OutboxMessageView>> ListParkedAsync(PageCriteria criteria, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(criteria);
        var request = pages.ToPageRequest(criteria, OutboxSorting);
        var page = await db.OutboxMessages.AsNoTracking()
            .Where(message => message.ParkedAt != null && message.PublishedAt == null)
            .ToPageAsync(request, OutboxSortMap, message => message.Id, cancellationToken);
        return page.Map(message => new OutboxMessageView(
            message.Id,
            message.Topic,
            message.MessageKey,
            message.EventType,
            message.SourceSearchId,
            message.Attempts,
            message.LastError,
            message.CreatedAt,
            message.ParkedAt!.Value));
    }

    /// <summary>Gives a parked message a fresh start so the relay publishes it again.</summary>
    public async Task ReplayParkedAsync(Guid id, CancellationToken cancellationToken)
    {
        var replayed = await db.OutboxMessages
            .Where(message => message.Id == id && message.ParkedAt != null && message.PublishedAt == null)
            .ExecuteUpdateAsync(
                set => set
                    .SetProperty(message => message.ParkedAt, (DateTimeOffset?)null)
                    .SetProperty(message => message.Attempts, 0)
                    .SetProperty(message => message.LastError, (string?)null),
                cancellationToken);
        if (replayed == 0)
        {
            throw new DomainException(RadarErrors.OutboxMessageNotFound, "No parked message exists with that id.");
        }
    }
}
