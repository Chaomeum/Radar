using Radar.Contracts;

namespace Radar.Sources.Classification;

/// <summary>A risk category found in the article and its severity.</summary>
/// <param name="Code">Code of <c>risk_categories</c>, e.g. <c>CorruptionFraud</c>.</param>
/// <param name="Severity">One of <see cref="Severities"/>.</param>
/// <param name="Criterion">Number and letter of the criterion met, e.g. <c>7(c)</c>; null for the classifier without AI.</param>
public sealed record RiskCategoryAssessment(string Code, string Severity, string? Criterion = null);
