namespace Radar.Api.Domain.Monitoring;

/// <summary>State of a monitoring run.</summary>
public enum MonitoringRunStatus
{
    /// <summary>Created; its screenings are being requested.</summary>
    Starting,

    /// <summary>Its screenings were requested and some has not ended.</summary>
    Running,

    /// <summary>Every screening ended (or the run timed out), the changes were computed and the client notified.</summary>
    Completed,

    /// <summary>It could not start, for example because the client has no active suppliers or sources.</summary>
    Failed,
}
