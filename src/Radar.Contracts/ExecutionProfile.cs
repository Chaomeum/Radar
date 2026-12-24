namespace Radar.Contracts;

/// <summary>Where a source runs: the topic suffix of <c>radar.search.requested.{profile}</c>.</summary>
public enum ExecutionProfile
{
    /// <summary>Plain HTTP calls in the .NET worker.</summary>
    Http,

    /// <summary>Headless browser (Playwright) in the .NET worker.</summary>
    Browser,

    /// <summary>Python worker, for sources with anti-bot protection.</summary>
    Python,

    /// <summary>
    /// Plain HTTP calls in the .NET worker, on their own topic and consumer loops: slow sources (those that use the risk
    /// classifier) routed here by the API so they do not hold the <see cref="Http"/> partitions (ADR 0011 step 5).
    /// </summary>
    Slow,
}
