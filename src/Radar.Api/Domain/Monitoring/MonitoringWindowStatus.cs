namespace Radar.Api.Domain.Monitoring;

/// <summary>What happened to a due window of a monitoring schedule.</summary>
public enum MonitoringWindowStatus
{
    /// <summary>A scheduled run was started for the window (possibly late).</summary>
    Executed,

    /// <summary>The scheduler was late enough that the window was skipped for the next one; no run exists for it.</summary>
    Missed,
}
