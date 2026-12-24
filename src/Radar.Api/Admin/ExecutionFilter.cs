using Radar.Api.Domain.Screening;
using Radar.Api.Infrastructure.Persistence;

namespace Radar.Api.Admin;

/// <summary>Filters of the history of executions.</summary>
/// <param name="Application">Only the screenings requested by this application.</param>
/// <param name="Tenant">Only the screenings of this tenant.</param>
/// <param name="Status">Only the screenings in this status.</param>
public sealed record ExecutionFilter(string? Application, string? Tenant, ScreeningStatus? Status);
