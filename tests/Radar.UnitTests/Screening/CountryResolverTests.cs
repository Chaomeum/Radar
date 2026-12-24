using Radar.Api.Screening;

namespace Radar.UnitTests.Screening;

public sealed class CountryResolverTests
{
    [Theory]
    [InlineData("PE", "PE")]
    [InlineData(" pe ", "PE")]
    [InlineData("PER", "PE")]
    [InlineData("Peru", "PE")]
    [InlineData("Perú", "PE")]
    [InlineData("PERÚ", "PE")]
    [InlineData("Estados Unidos", "US")]
    [InlineData("United States", "US")]
    [InlineData("colombia", "CO")]
    public void resolves_codes_and_names_to_alpha2(string value, string expected) =>
        Assert.Equal(expected, CountryResolver.Resolve(value));

    [Fact]
    public void lists_every_country_with_its_spanish_name()
    {
        Assert.Contains(("PE", "Perú"), CountryResolver.Countries);
        Assert.Equal("Perú", CountryResolver.NameOf("pe"));
        Assert.All(CountryResolver.Countries, country => Assert.Equal(country.Code, CountryResolver.Resolve(country.Name)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Atlantida")]
    [InlineData("ZZ")]
    public void returns_null_when_it_is_not_a_country(string? value) =>
        Assert.Null(CountryResolver.Resolve(value));
}
