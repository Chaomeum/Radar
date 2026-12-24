using FvIntegrityAi.Chassis.Errors;
using Radar.Api;
using Radar.Api.Suppliers;
using Radar.TestSupport;

namespace Radar.UnitTests.Suppliers;

public sealed class SupplierWorkbookReaderTests
{
    [Fact]
    public void reads_the_rows_skipping_blank_ones_and_keeps_their_row_number()
    {
        var file = XlsxBuilder.Suppliers(["Acme SAC", "Company", "PE", "20100070970"], [null, null, null, null], ["Juan Perez", "Person", "Spain", null]);

        var rows = SupplierWorkbookReader.Read(file, 10);

        Assert.Equal(2, rows.Count);
        Assert.Equal(2, rows[0].Number);
        Assert.Equal(4, rows[1].Number);
        Assert.Equal("Spain", rows[1].Country);
        Assert.Null(rows[1].TaxId);
    }

    [Fact]
    public void header_can_be_in_any_order_and_any_case()
    {
        var file = XlsxBuilder.Build([["TAX_ID", "Country", "Name", "Type"], ["20100070970", "PE", "Acme SAC", "Company"]]);

        var row = Assert.Single(SupplierWorkbookReader.Read(file, 10));

        Assert.Equal("Acme SAC", row.Name);
        Assert.Equal("20100070970", row.TaxId);
    }

    [Fact]
    public void template_is_a_valid_file_with_its_example_row()
    {
        var row = Assert.Single(SupplierWorkbookReader.Read(SupplierTemplate.Build(), 10));

        Assert.Equal("Perú", row.Country);
        Assert.Equal("Persona jurídica", row.Type);
        Assert.Equal("RUC", row.DocumentType);
        Assert.Equal("Proveedor", row.ThirdPartyType);
        Assert.Equal("20100070970", row.TaxId);
    }

    [Fact]
    public void reads_the_inventory_columns_with_their_spanish_headers()
    {
        var file = XlsxBuilder.Build([["Razón social", "Tipo de persona", "País", "Número de documento", "Nombre comercial", "Tipo de documento", "Tipo de tercero", "Sector"], ["Acme SAC", "Persona natural", "Perú", "20100070970", "Acme", "RUC", "Cliente", "Minería e hidrocarburos"]]);

        var row = Assert.Single(SupplierWorkbookReader.Read(file, 10));

        Assert.Equal("Acme", row.TradeName);
        Assert.Equal("Cliente", row.ThirdPartyType);
        Assert.Equal("Minería e hidrocarburos", row.Sector);
        Assert.Equal("Persona natural", row.Type);
    }

    [Fact]
    public void accepts_the_spanish_header()
    {
        var file = XlsxBuilder.Build([["Nombre", "Tipo", "País", "Documento fiscal"], ["Acme SAC", "Empresa", "Perú", "20100070970"]]);

        var row = Assert.Single(SupplierWorkbookReader.Read(file, 10));

        Assert.Equal("Acme SAC", row.Name);
        Assert.Equal("20100070970", row.TaxId);
    }

    [Theory]
    [InlineData("name,type,country")]
    [InlineData("name,type,country,taxId,email")]
    [InlineData("name,name,country,taxId")]
    public void rejects_a_wrong_header(string header)
    {
        var file = XlsxBuilder.Build([header.Split(','), ["Acme", "Company", "PE", "1"]]);

        var error = Assert.Throws<DomainException>(() => SupplierWorkbookReader.Read(file, 10));

        Assert.Equal(RadarErrors.SupplierImportInvalid, error.Error);
    }

    [Fact]
    public void rejects_a_file_without_suppliers()
    {
        Assert.Throws<DomainException>(() => SupplierWorkbookReader.Read(XlsxBuilder.Suppliers(), 10));
        Assert.Throws<DomainException>(() => SupplierWorkbookReader.Read(XlsxBuilder.Build([]), 10));
    }

    [Fact]
    public void rejects_a_file_that_is_not_a_workbook()
    {
        var error = Assert.Throws<DomainException>(() => SupplierWorkbookReader.Read("not a zip"u8.ToArray(), 10));

        Assert.Equal(RadarErrors.SupplierImportInvalid, error.Error);
    }

    [Fact]
    public void rejects_more_rows_than_the_limit()
    {
        var file = XlsxBuilder.Suppliers(["A1 SAC", "Company", "PE", null], ["B2 SAC", "Company", "PE", null], ["C3 SAC", "Company", "PE", null]);

        var error = Assert.Throws<DomainException>(() => SupplierWorkbookReader.Read(file, 2));

        Assert.Equal(RadarErrors.SupplierImportTooLarge, error.Error);
    }
}
