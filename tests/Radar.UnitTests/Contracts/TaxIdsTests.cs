using Radar.Contracts;

namespace Radar.UnitTests.Contracts;

public sealed class TaxIdsTests
{
    [Theory]
    [InlineData("20100055237", true)]
    [InlineData("20100047218", true)]
    [InlineData("20000000010", true)]
    [InlineData("20000000061", true)]
    [InlineData("20100055238", false)]
    [InlineData("30100055237", false)]
    [InlineData("2010005523", false)]
    [InlineData("2010005523A", false)]
    [InlineData(null, false)]
    public void validates_the_check_digit_and_the_prefix_of_the_peruvian_ruc(string? ruc, bool valid)
    {
        Assert.Equal(valid, TaxIds.IsValid(TaxIds.PeruRuc, ruc));
    }

    [Fact]
    public void an_unknown_checksum_rejects_any_document()
    {
        Assert.False(TaxIds.IsValid("co-nit", "20100055237"));
    }

    [Theory]
    [InlineData(" 201-0005.5237 ", "20100055237")]
    [InlineData("ab/12", "AB12")]
    [InlineData(" - ", null)]
    [InlineData(null, null)]
    public void removes_separators_and_converts_to_uppercase(string? taxId, string? expected)
    {
        Assert.Equal(expected, TaxIds.Normalize(taxId));
    }
}
