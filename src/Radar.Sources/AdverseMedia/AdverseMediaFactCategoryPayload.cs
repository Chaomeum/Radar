namespace Radar.Sources.AdverseMedia;

/// <summary>A category of an <see cref="AdverseMediaFactPayload"/>.</summary>
/// <param name="Code">Code of the risk taxonomy.</param>
/// <param name="Severity">Highest severity among the articles of the fact.</param>
public sealed record AdverseMediaFactCategoryPayload(string Code, string Severity);
