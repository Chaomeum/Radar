using Radar.Contracts;

namespace Radar.Api.Catalog;

/// <summary>A term of a risk category.</summary>
/// <param name="Language">Language of the term (ISO 639-1).</param>
/// <param name="Term">The term or phrase.</param>
public sealed record RiskTermView(string Language, string Term);
