using Radar.Api.SubjectTypes;

namespace Radar.UnitTests.SubjectTypes;

public sealed class SubjectTypeAliasNormalizerTests
{
    [Theory]
    [InlineData("Persona Jurídica", "personajuridica")]
    [InlineData("persona juridica", "personajuridica")]
    [InlineData("PERSONA_JURIDICA", "personajuridica")]
    [InlineData("Persona-Jurídica", "personajuridica")]
    [InlineData("PersonaJuridica", "personajuridica")]
    [InlineData("  Persona Natural ", "personanatural")]
    [InlineData("Niño", "nino")]
    [InlineData("Tipo 2", "tipo2")]
    public void the_value_is_reduced_to_lower_case_letters_and_digits_without_diacritics(string value, string expected) =>
        Assert.Equal(expected, SubjectTypeAliasNormalizer.Normalize(value));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" - _ . ")]
    public void a_value_without_letters_or_digits_is_empty(string? value) =>
        Assert.Equal(string.Empty, SubjectTypeAliasNormalizer.Normalize(value));
}
