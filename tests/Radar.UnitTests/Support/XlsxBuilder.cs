using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;

namespace Radar.TestSupport;

/// <summary>Builds small .xlsx files for the tests: the first row is the header; every cell is an inline string.</summary>
public static class XlsxBuilder
{
    /// <summary>The standard header of the supplier file.</summary>
    public static readonly string[] SupplierHeader = ["name", "type", "country", "taxId"];

    /// <summary>A workbook with one sheet with these rows.</summary>
    public static byte[] Build(IEnumerable<string?[]> rows, string sheetName = "suppliers") => BuildSheets([(sheetName, rows)]);

    /// <summary>A workbook with several sheets, in the order given.</summary>
    public static byte[] BuildSheets(IEnumerable<(string Name, IEnumerable<string?[]> Rows)> sheets)
    {
        using var stream = new MemoryStream();
        using (var document = SpreadsheetDocument.Create(stream, SpreadsheetDocumentType.Workbook))
        {
            var workbook = document.AddWorkbookPart();
            workbook.Workbook = new Workbook();
            var sheetList = new Sheets();
            var sheetId = 1u;
            foreach (var (name, rows) in sheets)
            {
                var part = workbook.AddNewPart<WorksheetPart>();
                var data = new SheetData();
                var rowIndex = 1u;
                foreach (var values in rows)
                {
                    var row = new Row { RowIndex = rowIndex };
                    for (var column = 0; column < values.Length; column++)
                    {
                        if (values[column] is { } text)
                        {
                            row.Append(new Cell
                            {
                                CellReference = $"{(char)('A' + column)}{rowIndex}",
                                DataType = CellValues.InlineString,
                                InlineString = new InlineString(new Text(text)),
                            });
                        }
                    }

                    data.Append(row);
                    rowIndex++;
                }

                part.Worksheet = new Worksheet(data);
                sheetList.Append(new Sheet { Id = workbook.GetIdOfPart(part), SheetId = sheetId++, Name = name });
            }

            workbook.Workbook.AppendChild(sheetList);
            workbook.Workbook.Save();
        }

        return stream.ToArray();
    }

    /// <summary>A supplier file: the standard header followed by the rows.</summary>
    public static byte[] Suppliers(params string?[][] rows) => Build([SupplierHeader, .. rows]);
}
