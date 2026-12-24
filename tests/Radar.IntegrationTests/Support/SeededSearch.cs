namespace Radar.IntegrationTests.Support;

/// <summary>A running search written by <see cref="ScreeningSeed"/> with the result id it expects.</summary>
public sealed record SeededSearch(Guid SearchId, Guid ResultId);
