using Radar.Api.Domain.Monitoring;

namespace Radar.Api.Infrastructure.Persistence;

/// <summary>One monitoring pass over the suppliers of a tenant: the screenings it asked for and what they found compared with the previous ones.</summary>
public sealed class MonitoringRun
{
    public Guid Id { get; set; }

    public Guid TenantId { get; set; }

    public Guid ApplicationId { get; set; }

    /// <summary>Identifies the window of the run; unique by tenant, so two instances cannot start the same one (<see cref="Monitoring.MonitoringWindow"/>).</summary>
    public required string WindowKey { get; set; }

    /// <summary>The schedule it belongs to; null for a run of the whole portfolio started by hand and for those before schedules existed.</summary>
    public Guid? ScheduleId { get; set; }

    /// <summary>Name of the schedule when the run started (it survives renaming or deleting the schedule).</summary>
    public string? ScheduleName { get; set; }

    /// <summary>Human description of the scope the run resolved when it started.</summary>
    public string? ScopeLabel { get; set; }

    /// <summary>Frequency of the schedule when the run started; null for a run without schedule.</summary>
    public MonitoringFrequency? ScheduleFrequency { get; set; }

    /// <summary>The <c>scope_all</c> of the schedule when the run started; null for a run without schedule.</summary>
    public bool? ScheduleScopeAll { get; set; }

    /// <summary>The <c>scope_filter</c> JSON of the schedule when the run started.</summary>
    public string? ScheduleScopeFilter { get; set; }

    public MonitoringTrigger RunTrigger { get; set; }

    public MonitoringRunStatus Status { get; set; }

    public DateTimeOffset? ScheduledFor { get; set; }

    public DateTimeOffset StartedAt { get; set; }

    public DateTimeOffset? CompletedAt { get; set; }

    public int SuppliersTotal { get; set; }

    public int SuppliersNewFindings { get; set; }

    public int SuppliersChanged { get; set; }

    public int SuppliersUnchanged { get; set; }

    public int SuppliersBaseline { get; set; }

    public int SuppliersFailed { get; set; }

    public string? ErrorCode { get; set; }

    public string? ErrorMessage { get; set; }
}
