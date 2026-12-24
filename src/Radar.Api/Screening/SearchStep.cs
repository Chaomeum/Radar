using System.Text.Json;
using Radar.Api.Domain.Screening;
using Radar.Contracts;

namespace Radar.Api.Screening;

/// <summary>One stage of the journey of a search: planned, queued, published, executing, answered.</summary>
/// <param name="Name">The stage.</param>
/// <param name="State"><c>Done</c>, <c>Active</c>, <c>Pending</c>, <c>Failed</c> or <c>Skipped</c>.</param>
/// <param name="At">When the stage happened, if it did.</param>
/// <param name="Detail">What happened in the stage.</param>
public sealed record SearchStep(string Name, string State, DateTimeOffset? At, string? Detail);
