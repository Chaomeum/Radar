using Radar.Contracts;
using Radar.Sources.Classification;
using Radar.UnitTests.Support;

namespace Radar.UnitTests.Classification;

public sealed class ClassificationKeyTests
{
    private static readonly IReadOnlyList<RiskCategoryDescriptor> Taxonomy =
        [ClassificationRequests.Category(7, "CorruptionFraud", "Corruption", Severities.High, ("es", "soborno"))];

    private static readonly RiskClassificationRequest Request = ClassificationRequests.For(
        ClassificationRequests.Andina,
        "Fiscalía investiga a Constructora Andina",
        Taxonomy,
        ["Constructora Andina habría pagado un soborno."]);

    private static readonly string Key = ClassificationKey.Compute(Request, TaxonomyRiskClassifier.ClassifierVersion);

    [Fact]
    public void the_same_input_gives_the_same_key_even_on_another_screening_date()
    {
        var later = Request with { ScreeningDate = Request.ScreeningDate.AddDays(30) };

        Assert.Equal(Key, ClassificationKey.Compute(later, TaxonomyRiskClassifier.ClassifierVersion));
        Assert.Matches("^[0-9a-f]{64}$", Key);
    }

    [Fact]
    public void another_classifier_version_gives_another_key()
    {
        Assert.NotEqual(Key, ClassificationKey.Compute(Request, FoundryRiskClassifier.PromptVersion));
    }

    [Fact]
    public void another_taxonomy_gives_another_key()
    {
        var taxonomy = new[] { Taxonomy[0] with { Terms = [.. Taxonomy[0].Terms, new RiskTermDescriptor { Language = "es", Term = "coima" }] } };

        Assert.NotEqual(Key, ClassificationKey.Compute(Request with { Categories = taxonomy }, TaxonomyRiskClassifier.ClassifierVersion));
    }

    [Fact]
    public void another_subject_name_gives_another_key()
    {
        var homonym = Request with { Subject = Request.Subject with { Name = "Constructora Andina del Sur S.A.C." } };

        Assert.NotEqual(Key, ClassificationKey.Compute(homonym, TaxonomyRiskClassifier.ClassifierVersion));
    }

    [Fact]
    public void other_snippets_give_another_key()
    {
        var other = Request with { Article = Request.Article with { Snippets = ["Constructora Andina fue absuelta."] } };

        Assert.NotEqual(Key, ClassificationKey.Compute(other, TaxonomyRiskClassifier.ClassifierVersion));
    }
}
