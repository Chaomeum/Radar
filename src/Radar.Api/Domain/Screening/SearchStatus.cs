namespace Radar.Api.Domain.Screening;

/// <summary>State of the search of one subject in one source.</summary>
public enum SearchStatus
{
    /// <summary>Planned; waiting for the relay to publish it.</summary>
    Pending,

    /// <summary>Published to the workers.</summary>
    Running,

    /// <summary>The source answered; the result is stored (or reused from the cache).</summary>
    Completed,

    /// <summary>The worker could not get an answer from the source.</summary>
    Failed,

    /// <summary>No answer arrived in time.</summary>
    Expired,

    /// <summary>Not run because the subject lacks a datum the source needs (for example, a valid RUC).</summary>
    Skipped,
}
