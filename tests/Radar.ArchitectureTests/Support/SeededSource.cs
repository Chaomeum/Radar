namespace Radar.ArchitectureTests.Support;

/// <summary>A row of <c>radar.sources</c> as a migration script inserts it.</summary>
internal sealed record SeededSource(string Code, string Country, string Category, string ExecutionProfile);
