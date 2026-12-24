namespace Radar.Api.Domain.Monitoring;

/// <summary>Why a supplier in the scope of a monitoring run was not screened by it.</summary>
public enum MonitoringExclusionReason
{
    /// <summary>Another run of the client already reviewed it within the deduplication window.</summary>
    Covered,

    /// <summary>It was beyond the most suppliers a run screens.</summary>
    OverLimit,
}
