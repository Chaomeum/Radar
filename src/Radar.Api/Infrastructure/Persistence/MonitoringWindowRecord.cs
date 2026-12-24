using Radar.Api.Domain.Monitoring;

namespace Radar.Api.Infrastructure.Persistence;

/// <summary>
/// One due window of a monitoring schedule and what became of it. Compliance is executed windows over expected windows; the delay of an
/// executed window is the start of its run minus <see cref="DueAt"/> (it is not stored).
/// </summary>
public sealed class MonitoringWindowRecord
{
    public Guid Id { get; set; }

    public Guid TenantId { get; set; }

    public Guid ScheduleId { get; set; }

    /// <summary>When the window was due.</summary>
    public DateTimeOffset DueAt { get; set; }

    /// <summary>The frequency of the schedule when the window was recorded.</summary>
    public MonitoringFrequency Frequency { get; set; }

    public MonitoringWindowStatus Status { get; set; }

    /// <summary>The run of the window; null when it was missed.</summary>
    public Guid? MonitoringRunId { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}
