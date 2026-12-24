namespace Radar.Api.Domain.Monitoring;

/// <summary>What started a monitoring run.</summary>
public enum MonitoringTrigger
{
    /// <summary>The scheduler, because the next run of the client was due.</summary>
    Scheduled,

    /// <summary>A user asked for it with run-now.</summary>
    Manual,
}
