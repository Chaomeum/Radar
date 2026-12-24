using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using Radar.Api.Screening;

namespace Radar.Api.Suppliers;

/// <summary>Builds the template of the supplier file: the header, one example row, drop-downs for the type, country, document type, third party type and sector, and the sheets with the countries (and their codes) and the sectors, in Spanish.</summary>
public static class SupplierTemplate
{
    /// <summary>The media type of an .xlsx file.</summary>
    public const string ContentType = Infrastructure.Excel.TabularWorkbook.ContentType;

    /// <summary>The file name the template is downloaded as.</summary>
    public const string FileName = "suppliers-template.xlsx";

    private const string CountriesSheet = "paises";
    private const string SectorsSheet = "sectores";
    private static readonly string[] DocumentTypes = ["RUC", "DNI", "CE", "PASAPORTE", "NIT", "CC", "RUT", "RFC", "CURP", "CUIT", "CUIL", "NIF", "CIF", "NIE", "CNPJ", "CPF", "OTRO"];
    private const uint TextStyle = 2;
    private const uint HeaderStyle = 1;

    /// <summary>The bytes of the template.</summary>
    public static byte[] Build()
    {
        using var stream = new MemoryStream();
        using (var document = SpreadsheetDocument.Create(stream, SpreadsheetDocumentType.Workbook))
        {
            var workbook = document.AddWorkbookPart();
            workbook.Workbook = new Workbook();
            workbook.AddNewPart<WorkbookStylesPart>().Stylesheet = Styles();

            var countries = CountryResolver.Countries;
            var suppliers = workbook.AddNewPart<WorksheetPart>();
            suppliers.Worksheet = SuppliersSheet(countries.Count);
            var list = workbook.AddNewPart<WorksheetPart>();
            list.Worksheet = CountriesSheetFor(countries);
            var sectors = workbook.AddNewPart<WorksheetPart>();
            sectors.Worksheet = new Worksheet(
                new Columns(new Column { Min = 1, Max = 1, Width = 36, CustomWidth = true }),
                new SheetData([new Row(TextCell("sector", HeaderStyle)) { RowIndex = 1 }, .. ThirdPartySectors.All.Select((code, i) => new Row(TextCell(ThirdPartySectors.Label(code))) { RowIndex = (uint)i + 2 })]));

            var sheets = workbook.Workbook.AppendChild(new Sheets());
            sheets.Append(
                new Sheet { Id = workbook.GetIdOfPart(suppliers), SheetId = 1, Name = SupplierWorkbookReader.SheetName },
                new Sheet { Id = workbook.GetIdOfPart(list), SheetId = 2, Name = CountriesSheet },
                new Sheet { Id = workbook.GetIdOfPart(sectors), SheetId = 3, Name = SectorsSheet });
            workbook.Workbook.Save();
        }

        return stream.ToArray();
    }

    private static Worksheet SuppliersSheet(int countryCount)
    {
        var data = new SheetData(
            new Row(SupplierWorkbookReader.SpanishColumns.Select(column => TextCell(column, HeaderStyle))) { RowIndex = 1 },
            new Row(TextCell("Proveedor de Ejemplo SAC"), TextCell("Persona jurídica"), TextCell("Perú"), TextCell("20100070970", TextStyle), TextCell("Ejemplo"), TextCell("RUC"), TextCell("Proveedor"), TextCell("Servicios profesionales")) { RowIndex = 2 });

        return new Worksheet(
            new SheetViews(new SheetView { WorkbookViewId = 0 }),
            new Columns(
                new Column { Min = 1, Max = 1, Width = 42, CustomWidth = true },
                new Column { Min = 2, Max = 3, Width = 18, CustomWidth = true },
                new Column { Min = 4, Max = 4, Width = 22, CustomWidth = true, Style = TextStyle },
                new Column { Min = 5, Max = 8, Width = 24, CustomWidth = true }),
            data,
            new DataValidations(
                List("B2:B10000", "\"Persona jurídica,Persona natural\""),
                List("C2:C10000", $"{CountriesSheet}!$A$2:$A${countryCount + 1}"),
                List("F2:F10000", $"\"{string.Join(",", DocumentTypes)}\""),
                List("G2:G10000", $"\"{string.Join(",", ThirdPartyTypes.All.Select(ThirdPartyTypes.Label))}\""),
                List("H2:H10000", $"{SectorsSheet}!$A$2:$A${ThirdPartySectors.All.Count + 1}"))
            { Count = 5 });
    }

    private static Worksheet CountriesSheetFor(IReadOnlyList<(string Code, string Name)> countries)
    {
        var data = new SheetData(new Row(TextCell("país", HeaderStyle), TextCell("código", HeaderStyle)) { RowIndex = 1 });
        var index = 2u;
        foreach (var (code, name) in countries)
        {
            data.Append(new Row(TextCell(name), TextCell(code)) { RowIndex = index++ });
        }

        return new Worksheet(new Columns(new Column { Min = 1, Max = 1, Width = 40, CustomWidth = true }, new Column { Min = 2, Max = 2, Width = 8, CustomWidth = true }), data);
    }

    private static DataValidation List(string range, string formula) => new(new Formula1(formula))
    {
        Type = DataValidationValues.List,
        AllowBlank = true,
        ShowErrorMessage = true,
        SequenceOfReferences = new ListValue<StringValue> { InnerText = range },
    };

    private static Cell TextCell(string value, uint style = 0) => new()
    {
        DataType = CellValues.InlineString,
        StyleIndex = style,
        InlineString = new InlineString(new Text(value)),
    };

    private static Stylesheet Styles() => new(
        new Fonts(new Font(), new Font(new Bold())) { Count = 2 },
        new Fills(new Fill(new PatternFill { PatternType = PatternValues.None }), new Fill(new PatternFill { PatternType = PatternValues.Gray125 })) { Count = 2 },
        new Borders(new Border()) { Count = 1 },
        new CellStyleFormats(new CellFormat()) { Count = 1 },
        new CellFormats(
            new CellFormat(),
            new CellFormat { FontId = 1, ApplyFont = true },
            new CellFormat { NumberFormatId = 49, ApplyNumberFormat = true })
        { Count = 3 });
}
