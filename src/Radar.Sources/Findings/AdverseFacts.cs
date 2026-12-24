using Radar.Contracts;
using Radar.Sources.Classification;

namespace Radar.Sources.Findings;

/// <summary>What the adverse sources do with a fact once its duplicates are grouped (ADR 0015).</summary>
public static class AdverseFacts
{
    /// <summary>Category of links with the government or politically exposed persons: reported, but not a conduct.</summary>
    public const string GovernmentLinkCategory = "GovernmentPepLinks";

    /// <summary>A fact is a conduct unless every category it has is a government/PEP link.</summary>
    public static bool IsConduct(IEnumerable<RiskCategoryAssessment> categories)
    {
        ArgumentNullException.ThrowIfNull(categories);
        var list = categories.ToList();
        return list.Count == 0 || list.Exists(category => category.Code != GovernmentLinkCategory);
    }

    /// <summary>
    /// The classified item becomes a finding: it is about the subject, relevant enough, and either adverse or a
    /// government/PEP link, which stays a finding although it is not adverse.
    /// </summary>
    public static bool IsFinding(RiskClassification? classification, decimal minRelevance) =>
        classification is { IsAboutSubject: true }
        && classification.Relevance >= minRelevance
        && (classification.IsAdverse || classification.Categories.Any(category => category.Code == GovernmentLinkCategory));

    /// <summary>Every category of the classifications once, with its highest severity, most severe first.</summary>
    public static IReadOnlyList<RiskCategoryAssessment> MergeCategories(IEnumerable<RiskClassification> classifications)
    {
        ArgumentNullException.ThrowIfNull(classifications);
        return [.. classifications
            .SelectMany(classification => classification.Categories)
            .GroupBy(category => category.Code, StringComparer.Ordinal)
            .Select(group => group.OrderByDescending(category => Severities.Rank(category.Severity)).First())
            .OrderByDescending(category => Severities.Rank(category.Severity))
            .ThenBy(category => category.Code, StringComparer.Ordinal)];
    }
}
