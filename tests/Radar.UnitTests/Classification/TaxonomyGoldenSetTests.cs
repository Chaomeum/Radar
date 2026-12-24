using Radar.Contracts;
using Radar.Sources.Classification;
using Radar.UnitTests.Support;

namespace Radar.UnitTests.Classification;

/// <summary>Labelled headlines that the taxonomy classifier must get right: conduct against mere mentions (ADR 0015).</summary>
public sealed class TaxonomyGoldenSetTests
{
    private static readonly RiskCategoryDescriptor[] Taxonomy =
    [
        ClassificationRequests.Category(5, "GovernmentPepLinks", "Government links", Severities.Low, ("es", "ministerio"), ("en", "minister")),
        ClassificationRequests.Category(6, "Litigation", "Litigation", Severities.Low, ("es", "litigio"), ("en", "litigation")),
        ClassificationRequests.Category(7, "CorruptionFraud", "Corruption and fraud", Severities.Medium, ("es", "soborno"), ("es", "coima"), ("en", "bribery"), ("en", "fraud")),
        ClassificationRequests.Category(10, "TerrorismOrganizedCrime", "Terrorism and organized crime", Severities.High, ("es", "narcotráfico"), ("es", "terrorismo"), ("en", "drug trafficking"), ("en", "terrorism")),
        ClassificationRequests.Category(14, "OtherAdverse", "Other adverse facts", Severities.Low, ("es", "multa"), ("es", "estafa")),
    ];

    private static readonly RiskCategoryAssessment Corruption = new("CorruptionFraud", Severities.Medium);
    private static readonly RiskCategoryAssessment CorruptionLow = new("CorruptionFraud", Severities.Low);
    private static readonly RiskCategoryAssessment Terrorism = new("TerrorismOrganizedCrime", Severities.High);
    private static readonly RiskCategoryAssessment TerrorismLow = new("TerrorismOrganizedCrime", Severities.Low);
    private static readonly RiskCategoryAssessment Government = new("GovernmentPepLinks", Severities.Low);

    private static readonly GoldenHeadline[] Golden =
    [
        // Accusations, investigations and convictions keep their severity.
        new("Fiscalía investiga a Constructora Andina por sobornos", "es", Involvements.Investigated, true, [Corruption], false),
        new("Acusan a Constructora Andina de pagar coimas", "es", Involvements.Accused, true, [Corruption], false),
        new("Constructora Andina fue condenada por narcotráfico", "es", Involvements.Sentenced, true, [Terrorism], false),
        new("Ministerio investiga a Constructora Andina por sobornos", "es", Involvements.Investigated, true, [Government, Corruption], false),
        new("Prosecutors charged Constructora Andina in a drug trafficking case", "en", Involvements.Accused, true, [Terrorism], false),
        new("Police investigate Constructora Andina over terrorism financing", "en", Involvements.Investigated, true, [Terrorism], false),
        new("Constructora Andina convicted of bribery", "en", Involvements.Sentenced, true, [Corruption], false),

        // Speeches and mere mentions: the subject is not the agent of the conduct.
        new("Constructora Andina: cero tolerancia con quienes delinquen y con el narcotráfico", "es", Involvements.Mentioned, true, [TerrorismLow], true),
        new("Constructora Andina condenó el terrorismo y llamó a combatir el narcotráfico", "es", Involvements.Mentioned, true, [TerrorismLow], true),
        new("Constructora Andina rechazó las coimas en el sector", "es", Involvements.Mentioned, true, [CorruptionLow], false),
        new("Constructora Andina lucha contra el narcotráfico", "es", Involvements.Mentioned, true, [TerrorismLow], true),
        new("Constructora Andina participa en un foro sobre narcotráfico", "es", Involvements.Mentioned, true, [TerrorismLow], true),
        new("Constructora Andina vows zero tolerance for bribery", "en", Involvements.Mentioned, true, [CorruptionLow], false),
        new("Constructora Andina CEO speaks of the fight against terrorism", "en", Involvements.Mentioned, true, [TerrorismLow], true),

        // Victims.
        new("Constructora Andina fue víctima de una estafa", "es", Involvements.Victim, false, [new RiskCategoryAssessment("OtherAdverse", Severities.Low)], false),
        new("Constructora Andina falls victim to a fraud scheme", "en", Involvements.Victim, false, [Corruption], false),
        new("Gremios condenan atentado contra Constructora Andina por terrorismo", "es", Involvements.Victim, false, [Terrorism], false),

        // Facts that are not conduct stay as findings but are not adverse.
        new("Ministerio de Vivienda contrata a Constructora Andina", "es", Involvements.Mentioned, false, [Government], true),
        new("Minister attends the opening of a Constructora Andina plant", "en", Involvements.Mentioned, false, [Government], true),
        new("Constructora Andina enfrenta un litigio con un proveedor", "es", Involvements.Mentioned, false, [new RiskCategoryAssessment("Litigation", Severities.Low)], true),
        new("Constructora Andina recibe una multa por retraso", "es", Involvements.Mentioned, false, [new RiskCategoryAssessment("OtherAdverse", Severities.Low)], true),
    ];

    public static TheoryData<string> Titles => [.. Golden.Select(headline => headline.Title)];

    [Theory]
    [MemberData(nameof(Titles))]
    public void the_headline_gets_its_expected_category_involvement_and_severity(string title)
    {
        var expected = Golden.Single(headline => headline.Title == title);

        var result = TaxonomyRiskClassifier.Classify(ClassificationRequests.For(ClassificationRequests.Andina, title, Taxonomy, language: expected.Language));

        Assert.Equal(expected.Involvement, result.Involvement);
        Assert.Equal(expected.IsAdverse, result.IsAdverse);
        Assert.Equal(expected.Categories.OrderBy(category => category.Code), result.Categories.OrderBy(category => category.Code));
    }

    [Fact]
    public void the_golden_set_covers_the_cases_that_the_previous_version_got_wrong()
    {
        Assert.Equal(9, Golden.Count(headline => headline.V1Wrong));
        Assert.Equal("taxonomy-v2", TaxonomyRiskClassifier.ClassifierVersion);
    }
}
