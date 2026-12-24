namespace Radar.Execution;

/// <summary>The <c>Radar:Diagnostics</c> section: switches that make the worker report more about what it does.</summary>
public sealed class DiagnosticsOptions
{
    public const string SectionName = "Radar:Diagnostics";

    /// <summary>
    /// Records one event per attempt against each source and sends them with the search result, for the call log of the
    /// execution history. Off by default (<c>Radar:Diagnostics:CaptureCalls</c>).
    /// </summary>
    public bool CaptureCalls { get; set; }
}
