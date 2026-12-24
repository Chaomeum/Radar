using FvIntegrityAi.Chassis.Errors;
using Radar.Api;
using Radar.Api.Suppliers;

namespace Radar.UnitTests.Suppliers;

public sealed class SupplierImportFileTests
{
    private static readonly SupplierOptions Limits = new() { MaxImportFileBytes = 100 };

    [Fact]
    public void accepts_an_xlsx_file()
    {
        SupplierImportFile.Check("suppliers.XLSX", SupplierTemplate.ContentType, 50, Limits);
    }

    [Theory]
    [InlineData("suppliers.csv", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", 50)]
    [InlineData("suppliers.xlsx", "text/csv", 50)]
    [InlineData("suppliers.xlsx", null, 50)]
    [InlineData("suppliers.xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", 0)]
    [InlineData(null, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", 50)]
    public void rejects_a_file_that_is_not_acceptable(string? name, string? contentType, long length)
    {
        var error = Assert.Throws<DomainException>(() => SupplierImportFile.Check(name, contentType, length, Limits));

        Assert.Equal(RadarErrors.SupplierImportInvalid, error.Error);
    }

    [Fact]
    public void rejects_a_file_over_the_size_limit()
    {
        var error = Assert.Throws<DomainException>(() => SupplierImportFile.Check("s.xlsx", SupplierTemplate.ContentType, 101, Limits));

        Assert.Equal(RadarErrors.SupplierImportTooLarge, error.Error);
    }
}
