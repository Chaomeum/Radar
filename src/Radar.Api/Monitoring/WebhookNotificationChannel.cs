using Microsoft.EntityFrameworkCore;
using Radar.Api.Infrastructure.Persistence;
using Radar.Api.Notifications;

namespace Radar.Api.Monitoring;

/// <summary>Queues the signed webhook of the application of the client; the dispatcher delivers it with its retries.</summary>
public sealed class WebhookNotificationChannel(RadarDbContext db) : INotificationChannel
{
    private readonly Dictionary<Guid, bool> _hasWebhook = [];

    /// <inheritdoc />
    public bool Handles(string type) => type is NotificationTypes.MonitoringRunCompleted or NotificationTypes.SupplierFindingsChanged;

    /// <inheritdoc />
    public async Task PublishAsync(NotificationMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        if (!_hasWebhook.TryGetValue(message.ApplicationId, out var enabled))
        {
            enabled = await db.Applications.AsNoTracking()
                .AnyAsync(app => app.Id == message.ApplicationId && app.IsActive && app.WebhookUrl != null && app.WebhookUrl != string.Empty, cancellationToken);
            _hasWebhook[message.ApplicationId] = enabled;
        }

        if (!enabled)
        {
            return;
        }

        var id = Guid.CreateVersion7();
        var body = new MonitoringWebhookEvent(WebhookEvents.CurrentVersion, id, message.Type, message.OccurredAt, message.TenantCode, message.Data);
        db.WebhookDeliveries.Add(new WebhookDelivery
        {
            Id = id,
            TenantId = message.TenantId,
            ApplicationId = message.ApplicationId,
            ScreeningRequestId = null,
            EventType = message.Type,
            Payload = WebhookEvents.Serialize(body),
            Status = WebhookStatus.Pending,
            NextAttemptAt = message.OccurredAt,
            CreatedAt = message.OccurredAt,
        });
    }
}
