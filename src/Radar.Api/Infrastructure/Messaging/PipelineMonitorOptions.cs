namespace Radar.Api.Infrastructure.Messaging;

/// <summary>Settings of the sampler of pipeline signals (<c>Radar:Pipeline</c>).</summary>
public sealed class PipelineMonitorOptions
{
    /// <summary>The configuration section.</summary>
    public const string SectionName = "Radar:Pipeline";

    /// <summary>Whether the sampler runs. Off, the pipeline gauges stay at zero.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Seconds between samples.</summary>
    public int SampleIntervalSeconds { get; set; } = 30;
}
