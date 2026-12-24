using Radar.Contracts;

namespace Radar.Api.Catalog;

/// <summary>A datum of the subject that a source needs.</summary>
/// <param name="Field">Field of the subject in the request (for example <c>taxId</c>).</param>
/// <param name="Description">What it must contain.</param>
public sealed record SourceRequirement(string Field, string Description);
