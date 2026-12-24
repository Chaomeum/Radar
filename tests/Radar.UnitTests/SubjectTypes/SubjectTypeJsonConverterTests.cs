using System.Text.Json;
using Radar.Api.SubjectTypes;
using Radar.Contracts;

namespace Radar.UnitTests.SubjectTypes;

public sealed class SubjectTypeJsonConverterTests
{
    private sealed record Body(SubjectType Type, SubjectType? Optional = null);

    private static JsonSerializerOptions Options(params (string Alias, SubjectType Type)[] aliases)
    {
        var snapshot = new SubjectTypeAliasSnapshot();
        snapshot.Replace(aliases.ToDictionary(alias => SubjectTypeAliasNormalizer.Normalize(alias.Alias), alias => alias.Type));
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        options.Converters.Insert(0, new SubjectTypeJsonConverter(snapshot));
        return options;
    }

    [Theory]
    [InlineData("Company", SubjectType.Company)]
    [InlineData("company", SubjectType.Company)]
    [InlineData("PERSON", SubjectType.Person)]
    [InlineData("Person", SubjectType.Person)]
    public void company_and_person_are_accepted_in_any_case_without_aliases(string value, SubjectType expected) =>
        Assert.Equal(expected, JsonSerializer.Deserialize<Body>($$"""{"type":"{{value}}"}""", Options())!.Type);

    [Theory]
    [InlineData("Persona Jurídica", SubjectType.Company)]
    [InlineData("PERSONA_JURIDICA", SubjectType.Company)]
    [InlineData("persona juridica", SubjectType.Company)]
    [InlineData("Persona Natural", SubjectType.Person)]
    public void a_configured_alias_is_translated(string value, SubjectType expected) =>
        Assert.Equal(
            expected,
            JsonSerializer.Deserialize<Body>(
                $$"""{"type":"{{value}}"}""",
                Options(("Persona Jurídica", SubjectType.Company), ("Persona Natural", SubjectType.Person)))!.Type);

    [Fact]
    public void an_alias_is_translated_for_an_optional_property_and_null_stays_null()
    {
        var options = Options(("natural", SubjectType.Person));

        Assert.Equal(SubjectType.Person, JsonSerializer.Deserialize<Body>("""{"type":"Company","optional":"Natural"}""", options)!.Optional);
        Assert.Null(JsonSerializer.Deserialize<Body>("""{"type":"Company","optional":null}""", options)!.Optional);
    }

    [Theory]
    [InlineData("\"Animal\"")]
    [InlineData("\"\"")]
    [InlineData("true")]
    [InlineData("{}")]
    public void an_unknown_value_is_rejected_saying_what_is_accepted(string json)
    {
        var failure = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Body>($$"""{"type":{{json}}}""", Options(("natural", SubjectType.Person))));

        Assert.Contains("Use Company, Person or one of the configured aliases", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void a_value_is_rejected_again_once_its_alias_is_gone() =>
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Body>("""{"type":"natural"}""", Options()));

    [Fact]
    public void a_number_keeps_the_behaviour_of_the_default_enum_converter() =>
        Assert.Equal(SubjectType.Person, JsonSerializer.Deserialize<Body>("""{"type":1}""", Options())!.Type);

    [Fact]
    public void the_canonical_name_is_written()
    {
        var json = JsonSerializer.Serialize(new Body(SubjectType.Company, SubjectType.Person), Options(("natural", SubjectType.Person)));

        Assert.Equal("""{"type":"Company","optional":"Person"}""", json);
    }
}
