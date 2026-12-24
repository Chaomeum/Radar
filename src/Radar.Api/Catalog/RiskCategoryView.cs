using Radar.Contracts;

namespace Radar.Api.Catalog;

/// <summary>A category of the EY risk taxonomy (risk map) used to classify the findings.</summary>
/// <param name="Number">Number of the category (1-14).</param>
/// <param name="Code">Code that the findings carry in <c>riskCategory</c>.</param>
/// <param name="Name">Name of the category.</param>
/// <param name="Definition">Short definition.</param>
/// <param name="DefaultSeverity">Severity given by the classifier without AI.</param>
/// <param name="Terms">Terms by language that the classifier without AI looks for.</param>
public sealed record RiskCategoryView(int Number, string Code, string Name, string Definition, string DefaultSeverity, IReadOnlyList<RiskTermView> Terms);
