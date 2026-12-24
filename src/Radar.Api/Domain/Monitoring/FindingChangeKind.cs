namespace Radar.Api.Domain.Monitoring;

/// <summary>How one finding differs between two screenings of a supplier.</summary>
public enum FindingChangeKind
{
    /// <summary>The finding is in the new screening and was not in the previous one.</summary>
    New,

    /// <summary>The finding was in the previous screening and is no longer there.</summary>
    Resolved,

    /// <summary>The finding is in both and its severity went up.</summary>
    SeverityIncreased,
}
