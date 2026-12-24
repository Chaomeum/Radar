using Radar.Api.Domain.Screening;
using Radar.Api.Infrastructure.Persistence;
using Radar.Contracts;

namespace Radar.Api.Screening;

/// <summary>What the planner decided for one source.</summary>
/// <param name="Source">The source.</param>
/// <param name="Status"><see cref="SearchStatus.Pending"/> (to publish), <see cref="SearchStatus.Completed"/> (from the cache) or <see cref="SearchStatus.Skipped"/>.</param>
/// <param name="ErrorCode">Why it was skipped.</param>
/// <param name="ErrorMessage">Why it was skipped, for people.</param>
/// <param name="CachedResultId">The result reused from the cache.</param>
public sealed record PlannedSearch(Source Source, SearchStatus Status, string? ErrorCode, string? ErrorMessage, Guid? CachedResultId);
