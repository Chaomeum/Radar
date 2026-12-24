using Radar.Api.Infrastructure.Persistence;
using Radar.Api.Notifications;

namespace Radar.Api.Monitoring;

/// <summary>Puts the summary of a run in the inbox of the portal.</summary>
public sealed class InAppNotificationChannel(RadarDbContext db) : INotificationChannel
{
    /// <inheritdoc />
    public bool Handles(string type) => type == NotificationTypes.MonitoringRunCompleted;

    /// <inheritdoc />
    public Task PublishAsync(NotificationMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        db.Notifications.Add(new PortalNotification
        {
            Id = Guid.CreateVersion7(),
            TenantId = message.TenantId,
            NotificationType = message.Type,
            Payload = WebhookEvents.Serialize(message.Data),
            Link = message.Link,
            MonitoringRunId = message.RunId,
            CreatedAt = message.OccurredAt,
        });
        return Task.CompletedTask;
    }
}
