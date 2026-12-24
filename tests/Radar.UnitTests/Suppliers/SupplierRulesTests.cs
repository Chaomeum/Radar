using Radar.Api.Suppliers;
using Radar.Contracts;

namespace Radar.UnitTests.Suppliers;

public sealed class SupplierRulesTests
{
    [Fact]
    public void normalizes_a_valid_supplier()
    {
        var result = SupplierRules.Validate("  ALICORP   S.A.A. ", "company", "Peru", "201-0005-5237");

        var input = Assert.IsType<SupplierInput>(result.Input);
        Assert.Equal("ALICORP S.A.A.", input.Name);
        Assert.Equal(SubjectType.Company, input.Type);
        Assert.Equal("PE", input.Country);
        Assert.Equal("20100055237", input.TaxId);
    }

    [Theory]
    [InlineData("Empresa", SubjectType.Company)]
    [InlineData("persona", SubjectType.Person)]
    [InlineData("Person", SubjectType.Person)]
    public void accepts_the_spanish_and_english_types(string type, SubjectType expected)
    {
        Assert.Equal(expected, SupplierRules.Validate("Acme SAC", type, "PE", null).Input?.Type);
    }

    [Theory]
    [InlineData("Persona jurídica", SubjectType.Company)]
    [InlineData("Persona natural", SubjectType.Person)]
    public void accepts_the_names_of_the_two_kinds_of_person(string type, SubjectType expected)
    {
        Assert.Equal(expected, SupplierRules.Validate("Acme SAC", type, "PE", null).Input?.Type);
    }

    [Fact]
    public void normalizes_the_inventory_data()
    {
        var result = SupplierRules.Validate("Acme SAC", "company", "PE", "20100070970", " Acme ", "carné de extranjería", "Cliente", "Minería e hidrocarburos");

        var inventory = Assert.IsType<SupplierInventory>(result.Input?.Inventory);
        Assert.Equal("Acme", inventory.TradeName);
        Assert.Equal("CE", inventory.DocumentType);
        Assert.Equal("Customer", inventory.ThirdPartyType);
        Assert.Equal("Mining", inventory.Sector);
    }

    [Fact]
    public void rejects_unknown_inventory_values()
    {
        var result = SupplierRules.Validate("Acme SAC", "company", "PE", null, null, "not valid!", "Vecino", "Pesca deportiva");

        Assert.Null(result.Input);
        Assert.Equal(["documentType", "thirdPartyType", "sector"], result.Issues.Select(issue => issue.Field));
    }

    [Theory]
    [InlineData("PER")]
    [InlineData("pe")]
    [InlineData("Perú")]
    [InlineData("Peru")]
    public void accepts_codes_and_names_of_the_country(string country)
    {
        Assert.Equal("PE", SupplierRules.Validate("Acme SAC", "Company", country, null).Input?.Country);
    }

    [Theory]
    [InlineData("Acme SAC", "Supplier", "PE", null, "type", SupplierRowCodes.TypeInvalid)]
    [InlineData("Acme SAC", "1", "PE", null, "type", SupplierRowCodes.TypeInvalid)]
    [InlineData("Acme SAC", "Company", "ZZ", null, "country", SupplierRowCodes.CountryInvalid)]
    [InlineData("Acme SAC", "Company", null, null, "country", SupplierRowCodes.CountryInvalid)]
    [InlineData("A", "Company", "PE", null, "name", SupplierRowCodes.NameInvalid)]
    [InlineData(null, "Company", "PE", null, "name", SupplierRowCodes.NameInvalid)]
    [InlineData("Acme SAC", "Company", "PE", "20 1/0*", "taxId", SupplierRowCodes.TaxIdInvalid)]
    public void reports_each_invalid_field(string? name, string? type, string? country, string? taxId, string field, string code)
    {
        var result = SupplierRules.Validate(name, type, country, taxId);

        Assert.Null(result.Input);
        Assert.Contains(result.Issues, issue => issue.Field == field && issue.Code == code);
    }

    [Fact]
    public void identity_is_the_tax_id_when_there_is_one_and_the_name_when_there_is_not()
    {
        var renamed = SupplierRules.Validate("Acme SAC", "Company", "PE", "20100070970").Input!.Key == SupplierRules.Validate("Other Name SAC", "Company", "PE", "20100070970").Input!.Key;
        var sameNameOtherCase = SupplierRules.Validate("acme sac", "Company", "PE", null).Input!.Key == SupplierRules.Validate("ACME SAC", "Company", "PE", null).Input!.Key;
        var otherCountry = SupplierRules.Validate("Acme SAC", "Company", "PE", null).Input!.Key == SupplierRules.Validate("Acme SAC", "Company", "CO", null).Input!.Key;

        Assert.True(renamed);
        Assert.True(sameNameOtherCase);
        Assert.False(otherCountry);
    }
}
