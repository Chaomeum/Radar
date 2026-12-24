namespace Radar.Api.Domain.Screening;

/// <summary>State of a screening request.</summary>
public enum ScreeningStatus
{
    /// <summary>Accepted; its searches are waiting to be published.</summary>
    Pending,

    /// <summary>At least one search was published and has not ended.</summary>
    Running,

    /// <summary>Every search ended and none failed or expired (a skipped search is not an error: the source does not apply to the subject).</summary>
    Completed,

    /// <summary>Every search ended but at least one failed or expired: the results are partial and those sources must be consulted again.</summary>
    CompletedWithErrors,
}
