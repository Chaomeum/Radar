namespace Radar.Contracts;

/// <summary>How far a reuse level of ADR 0012 goes: off, computed but not served (shadow), or served.</summary>
public enum ReuseMode
{
    /// <summary>Nothing is reused.</summary>
    Off,

    /// <summary>What would be reused is computed and measured, but the live answer is served.</summary>
    Shadow,

    /// <summary>What can be reused is served.</summary>
    On,
}
