using Radar.Contracts;
using Radar.Sources.Classification;
using Radar.Sources.Findings;

namespace Radar.UnitTests.Sources.Findings;

public sealed class AdverseFactsTests
{
    [Fact]
    public void only_government_links_are_not_a_conduct()
    {
        Assert.False(AdverseFacts.IsConduct([new RiskCategoryAssessment("GovernmentPepLinks", Severities.Low)]));
        Assert.True(AdverseFacts.IsConduct([new RiskCategoryAssessment("GovernmentPepLinks", Severities.Low), new RiskCategoryAssessment("Corruption", Severities.High)]));
    }

    [Fact]
    public void merged_categories_keep_each_code_once_with_its_highest_severity()
    {
        var merged = AdverseFacts.MergeCategories(
        [
            Classification(new RiskCategoryAssessment("A", Severities.Low), new RiskCategoryAssessment("B", Severities.High)),
            Classification(new RiskCategoryAssessment("A", Severities.Medium)),
        ]);

        Assert.Equal([("B", Severities.High), ("A", Severities.Medium)], merged.Select(category => (category.Code, category.Severity)));
    }

    private static RiskClassification Classification(params RiskCategoryAssessment[] categories) => new()
    {
        IsAboutSubject = true,
        Relevance = 1,
        IsAdverse = true,
        Categories = categories,
        Involvement = Involvements.Accused,
        Summary = "s",
        ClassifierVersion = "t",
    };
}
