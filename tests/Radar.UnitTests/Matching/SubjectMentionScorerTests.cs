using Radar.Contracts;
using Radar.Sources.Matching;

namespace Radar.UnitTests.Matching;

public sealed class SubjectMentionScorerTests
{
    // minMentionScore of AM in the catalog: below it an article is discarded before the classifier.
    private const decimal MinMentionScore = 0.5m;

    private const string Listing = """
        OFICIALIA DE CUMPLIMIENTO EN PREVENCIÓN DE LAVADO DE ACTIVOS Y FINANCIAMIENTO DEL TERRORISMO
        10 PRUEBA CASTILLO ANA LUCIA SUBGERENTE
        31 ROSALES COCA PEDRO DANIEL JEFE DE SECCIÓN
        52 GARCIA FICTICIO LUIS ROLANDO GERENTE (E) GERENCIA DE TECNOLOGÍA DE INFORMACIÓN
        61 EJEMPLO CORONEL WALTER HUGO JEFE SECCIÓN SUBGERENCIA PREVENCIÓN DEL FRAUDE
        96 POMA VALDIVIESO HECTOR DANIEL ANALISTA
        """;

    [Fact]
    public void a_company_written_with_another_legal_form_and_case_is_a_full_mention()
    {
        Assert.Equal(1m, SubjectMentionScorer.Score("Constructora Andina S.A.C.", SubjectType.Company, "La obra fue adjudicada a CONSTRUCTORA ANDINA SAC en 2025."));
    }

    [Fact]
    public void a_person_needs_two_of_their_names_together()
    {
        const string text = "Gabriela Prueba Ficticio - Gerente de Cumplimiento y Riesgos\nCuento con 25 años de experiencia profesional en los Sistemas Financieros de Perú y Bolivia.";

        Assert.Equal(0m, SubjectMentionScorer.Score("Daniel Arturo Ficticio Ejemplo", SubjectType.Person, text));
    }

    [Fact]
    public void the_names_of_a_person_scattered_over_the_rows_of_a_listing_are_not_a_mention()
    {
        Assert.Equal(0m, SubjectMentionScorer.Score("Daniel Arturo Ficticio Ejemplo", SubjectType.Person, Listing));
    }

    [Fact]
    public void a_listing_row_with_surnames_first_and_without_accents_is_a_mention()
    {
        var mentions = SubjectMentionScorer.Find("Ana Lucía Prueba Castillo", SubjectType.Person, Listing, MinMentionScore);

        Assert.True(mentions.Score >= MinMentionScore, $"Score {mentions.Score}");
        Assert.Equal(["10 PRUEBA CASTILLO ANA LUCIA SUBGERENTE"], mentions.Snippets);
    }
}
