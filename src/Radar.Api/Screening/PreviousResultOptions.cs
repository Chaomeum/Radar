using Radar.Contracts;

namespace Radar.Api.Screening;

/// <summary>
/// The <c>Radar:Reuse:PreviousResult</c> section (ADR 0012, point 4): whether a search request carries the last complete
/// result of the subject in that source as input of the source. Off by default.
/// </summary>
public sealed class PreviousResultOptions
{
    /// <summary>The configuration section.</summary>
    public const string SectionName = "Radar:Reuse:PreviousResult";

    /// <summary>The largest payload attached: 512 KB, above the largest measured AM payload (296 KB, ADR 0012 phase 0).</summary>
    public const int DefaultMaxBytes = 512 * 1024;

    /// <summary>
    /// <see cref="ReuseMode.Off"/> (default) attaches nothing; <see cref="ReuseMode.Shadow"/> and <see cref="ReuseMode.On"/>
    /// attach it and tell the source, in the message, whether it may serve what it reuses.
    /// </summary>
    public ReuseMode Mode { get; set; } = ReuseMode.Off;

    /// <summary>Largest payload, in UTF-8 bytes, that is attached; a larger previous result is not attached.</summary>
    public int MaxBytes { get; set; } = DefaultMaxBytes;
}
