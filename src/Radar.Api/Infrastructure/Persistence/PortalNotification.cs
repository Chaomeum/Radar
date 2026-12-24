namespace Radar.Api.Infrastructure.Persistence;

/// <summary>A message in the inbox of a tenant, shown in the portal. Read and archived states are shared by the whole tenant.</summary>
public sealed class PortalNotification
{
    public Guid Id { get; set; }

    public Guid TenantId { get; set; }

    /// <summary>For example <c>monitoring.run.completed</c>.</summary>
    public required string NotificationType { get; set; }

    /// <summary>JSON body of the notification.</summary>
    public required string Payload { get; set; }

    /// <summary>Portal route the notification points to.</summary>
    public string? Link { get; set; }

    public Guid? MonitoringRunId { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset? ReadAt { get; set; }

    /// <summary>When it was archived; null while it is in the inbox. Shared by the whole tenant, like the read state.</summary>
    public DateTimeOffset? ArchivedAt { get; set; }
}
