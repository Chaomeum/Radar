using Radar.Contracts;
using Radar.Sources.Classification;
using Radar.UnitTests.Support;

namespace Radar.UnitTests.Classification;

public sealed class TaxonomyRiskClassifierTests
{
    private static readonly RiskCategoryDescriptor[] Taxonomy =
    [
        ClassificationRequests.Category(5, "GovernmentPepLinks", "Vínculos con el gobierno", Severities.Low, ("es", "ministerio"), ("en", "minister")),
        ClassificationRequests.Category(7, "CorruptionFraud", "Corrupción y fraude", Severities.Medium, ("es", "soborno"), ("es", "coima"), ("en", "bribery")),
        ClassificationRequests.Category(10, "TerrorismOrganizedCrime", "Terrorismo y crimen organizado", Severities.High, ("es", "narcotráfico"), ("es", "terrorismo")),
        ClassificationRequests.Category(14, "OtherAdverse", "Otros hechos adversos", Severities.Low, ("es", "multa"), ("es", "estafa")),
    ];

    [Fact]
    public void an_investigated_subject_with_a_term_of_a_category_is_adverse()
    {
        const string title = "Fiscalía investiga a Constructora Andina por sobornos";

        var result = Classify(title);

        Assert.True(result.IsAboutSubject);
        Assert.Equal(1m, result.Relevance);
        Assert.True(result.IsAdverse);
        Assert.Equal([new RiskCategoryAssessment("CorruptionFraud", Severities.Medium)], result.Categories);
        Assert.Equal(Involvements.Investigated, result.Involvement);
        Assert.Equal(title, result.EvidenceQuote);
        Assert.Equal("Note with terms of Corrupción y fraude (the subject is listed as investigated). Terms: 'soborno'.", result.Summary);
        Assert.Equal(TaxonomyRiskClassifier.ClassifierVersion, result.ClassifierVersion);
        Assert.Null(result.FallbackReason);
    }

    [Fact]
    public void a_victim_keeps_the_category_but_is_not_adverse()
    {
        var result = Classify("Constructora Andina fue víctima de una estafa millonaria");

        Assert.False(result.IsAdverse);
        Assert.Equal([new RiskCategoryAssessment("OtherAdverse", Severities.Low)], result.Categories);
        Assert.Equal(Involvements.Victim, result.Involvement);
        Assert.Equal("The subject appears as a victim in a note about Otros hechos adversos. Terms: 'estafa'.", result.Summary);
    }

    [Theory]
    [InlineData("Gremios condenan atentado contra Constructora Andina por terrorismo")]
    [InlineData("Constructora Andina denuncia ataque de narcotráfico a su campamento")]
    public void a_subject_hit_by_an_attack_is_a_victim_even_when_someone_condemns_or_reports(string title)
    {
        var result = Classify(title);

        Assert.Equal(Involvements.Victim, result.Involvement);
        Assert.False(result.IsAdverse);
    }

    [Fact]
    public void a_subject_accused_in_an_attack_note_stays_accused()
    {
        var result = Classify("Líder acusa a Constructora Andina de contratar sicarios en el ataque por narcotráfico");

        Assert.Equal(Involvements.Accused, result.Involvement);
        Assert.True(result.IsAdverse);
    }

    [Fact]
    public void a_conduct_category_of_a_subject_only_mentioned_is_capped_at_low()
    {
        var result = Classify("Constructora Andina participa con el Ministerio en foro sobre narcotráfico");

        Assert.True(result.IsAdverse);
        Assert.Equal(Involvements.Mentioned, result.Involvement);
        Assert.Equal(
            [new RiskCategoryAssessment("GovernmentPepLinks", Severities.Low), new RiskCategoryAssessment("TerrorismOrganizedCrime", Severities.Low)],
            result.Categories);
        Assert.Equal(
            "Note with terms of Vínculos con el gobierno, Terrorismo y crimen organizado (the subject is only mentioned). Terms: 'ministerio', 'narcotráfico'.",
            result.Summary);
    }

    [Fact]
    public void the_catch_all_category_is_dropped_when_a_conduct_is_found()
    {
        var result = Classify("Sancionan con multa a Constructora Andina por sobornos");

        Assert.Equal(Involvements.Sentenced, result.Involvement);
        Assert.Equal([new RiskCategoryAssessment("CorruptionFraud", Severities.Medium)], result.Categories);
    }

    [Fact]
    public void the_catch_all_category_stays_next_to_categories_that_are_not_a_conduct()
    {
        var result = Classify("Ministerio impone multa a Constructora Andina");

        Assert.Equal(Involvements.Mentioned, result.Involvement);
        Assert.Equal(
            [new RiskCategoryAssessment("GovernmentPepLinks", Severities.Low), new RiskCategoryAssessment("OtherAdverse", Severities.Low)],
            result.Categories);
    }

    [Fact]
    public void an_article_without_terms_is_not_adverse()
    {
        var result = Classify("Constructora Andina inaugura planta en Arequipa");

        Assert.True(result.IsAboutSubject);
        Assert.False(result.IsAdverse);
        Assert.Empty(result.Categories);
        Assert.Null(result.EvidenceQuote);
        Assert.Equal("No risk taxonomy terms were found.", result.Summary);
    }

    [Fact]
    public void the_terms_of_a_fragment_count_and_the_quote_is_that_fragment()
    {
        const string snippet = "La fiscalía investiga el pago de coimas a funcionarios por Constructora Andina SAC.";

        var result = TaxonomyRiskClassifier.Classify(ClassificationRequests.For(ClassificationRequests.Andina, "Obras en debate", Taxonomy, [snippet]));

        Assert.Equal([new RiskCategoryAssessment("CorruptionFraud", Severities.Medium)], result.Categories);
        Assert.Equal(snippet, result.EvidenceQuote);
        Assert.Equal(1m, result.Relevance);
    }

    [Fact]
    public void another_person_with_one_of_the_names_is_not_the_subject()
    {
        var subject = new ClassificationSubject("Carlos Ejemplo Ramírez", SubjectType.Person, "PE", null);

        var result = TaxonomyRiskClassifier.Classify(ClassificationRequests.For(subject, "Carlos Pérez fue detenido por robo", Taxonomy), "timeout");

        Assert.Equal(0m, result.Relevance);
        Assert.False(result.IsAboutSubject);
        Assert.Equal("timeout", result.FallbackReason);
        Assert.Equal(TaxonomyRiskClassifier.ClassifierVersion, result.ClassifierVersion);
    }

    [Theory]
    [InlineData("es", false)]
    [InlineData("en", true)]
    [InlineData("fr", true)]
    [InlineData(null, true)]
    public void only_the_terms_in_the_language_of_the_article_are_looked_for(string? language, bool found)
    {
        RiskCategoryDescriptor[] taxonomy =
        [
            ClassificationRequests.Category(5, "GovernmentPepLinks", "Vínculos con el gobierno", Severities.Low, ("es", "ministro"), ("en", "minister")),
        ];

        var result = TaxonomyRiskClassifier.Classify(
            ClassificationRequests.For(ClassificationRequests.Andina, "Ministerio de Vivienda contrata a Constructora Andina", taxonomy, language: language));

        Assert.Equal(found, result.Categories.Count == 1);
    }

    [Theory]
    [InlineData("PAGO DE SOBORNOS", "SOBORNO", true)]
    [InlineData("ROBOS EN OBRAS", "ROBO", true)]
    [InlineData("ROBOTICA", "ROBO", false)]
    [InlineData("ESTAFADOR", "ESTAFA", true)]
    [InlineData("ESTAFADORES", "ESTAFA", false)]
    [InlineData("ROBOS", "ROB", false)]
    [InlineData("POR LAVADO DE ACTIVOS", "LAVADO DE ACTIVOS", true)]
    [InlineData("LAVADOS DE ACTIVOS", "LAVADO DE ACTIVOS", false)]
    [InlineData("LAVADO", "LAVADO DE ACTIVOS", false)]
    public void a_term_matches_whole_words_with_a_short_ending_on_the_last_one(string text, string term, bool expected)
    {
        Assert.Equal(expected, TaxonomyRiskClassifier.ContainsTerm(text.Split(' '), term.Split(' ')));
    }

    private static RiskClassification Classify(string title) =>
        TaxonomyRiskClassifier.Classify(ClassificationRequests.For(ClassificationRequests.Andina, title, Taxonomy));
}
