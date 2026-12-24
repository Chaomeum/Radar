namespace Radar.IntegrationTests.Support;

/// <summary>A screening written by <see cref="ScreeningSeed"/>: its id, its tenant and application, its tenant code and the searches it holds by source code.</summary>
public sealed record SeededScreening(Guid ScreeningId, Guid TenantId, Guid ApplicationId, string TenantCode, IReadOnlyDictionary<string, SeededSearch> Searches);
