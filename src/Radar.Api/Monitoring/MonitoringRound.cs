namespace Radar.Api.Monitoring;

/// <summary>What a round of the <see cref="MonitoringScheduler"/> did.</summary>
/// <param name="Started">Runs claimed and launched.</param>
/// <param name="Resumed">Runs left in Starting that were launched again, or launched for the first time when started by hand in the background.</param>
/// <param name="Completed">Runs closed, with their notifications.</param>
/// <param name="Released">Screenings released by the rounds of paced runs (<see cref="MonitoringOptions.PacedRelease"/>).</param>
internal sealed record MonitoringRound(int Started, int Resumed, int Completed, int Released = 0);
