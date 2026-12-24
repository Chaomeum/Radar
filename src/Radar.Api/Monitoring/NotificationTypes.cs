namespace Radar.Api.Monitoring;

/// <summary>The types of notification Radar sends; they are also the event types of the webhooks.</summary>
public static class NotificationTypes
{
    /// <summary>A monitoring run ended: counts of suppliers with new findings, changed, unchanged and failed.</summary>
    public const string MonitoringRunCompleted = "monitoring.run.completed";

    /// <summary>The findings of a supplier changed in a monitoring run.</summary>
    public const string SupplierFindingsChanged = "supplier.findings.changed";
}
