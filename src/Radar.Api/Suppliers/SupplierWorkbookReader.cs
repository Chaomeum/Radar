using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using FvIntegrityAi.Chassis.Errors;

namespace Radar.Api.Suppliers;

/// <summary>
/// Reads the suppliers of an .xlsx file: the sheet named <c>suppliers</c> (or the first one) whose first non-empty row is the header with exactly
/// the columns name, type, country and taxId (and the optional tradeName, documentType, thirdPartyType and sector), in any order. It validates the file as a whole and leaves the validation of each row to <see cref="SupplierRules"/>.
/// </summary>
public static class SupplierWorkbookReader
{
    /// <summary>The name of the sheet the template uses.</summary>
    public const string SheetName = "suppliers";

    /// <summary>The columns of the file, in the order of the template.</summary>
    public static readonly IReadOnlyList<string> Columns = ["name", "type", "country", "taxId"];

    /// <summary>The header of the template, in Spanish; the English <see cref="Columns"/> are still accepted.</summary>
    public static readonly IReadOnlyList<string> SpanishColumns = ["razón social", "tipo de persona", "país", "número de documento", "nombre comercial", "tipo de documento", "tipo de tercero", "sector"];

    // Spanish headers (letters only, lower case, no accents) and their English column.
    private static readonly Dictionary<string, string> HeaderAliases = new(StringComparer.Ordinal)
    {
        ["nombre"] = "name",
        ["tipo"] = "type",
        ["pais"] = "country",
        ["documentofiscal"] = "taxid",
        ["razonsocial"] = "name",
        ["tipodepersona"] = "type",
        ["numerodedocumento"] = "taxid",
        ["ndedocumento"] = "taxid",
        ["nombrecomercial"] = "tradename",
        ["tipodedocumento"] = "documenttype",
        ["tipodetercero"] = "thirdpartytype",
    };

    /// <summary>The optional inventory columns, which an old file of four columns does not have.</summary>
    public static readonly IReadOnlyList<string> OptionalColumns = ["tradeName", "documentType", "thirdPartyType", "sector"];

    private const long MaxUncompressedBytes = 50L * 1024 * 1024;

    /// <summary>Reads the data rows; blank rows are skipped.</summary>
    /// <param name="content">The bytes of the .xlsx file.</param>
    /// <param name="maxRows">Most data rows allowed.</param>
    /// <exception cref="DomainException">The file is not a readable workbook, its header is wrong, it has no rows or it has too many.</exception>
    public static IReadOnlyList<SupplierRow> Read(byte[] content, int maxRows)
    {
        ArgumentNullException.ThrowIfNull(content);
        try
        {
            EnsureNotABomb(content);
            using var stream = new MemoryStream(content, writable: false);
            using var document = SpreadsheetDocument.Open(stream, false);
            return ReadSheet(document, maxRows);
        }
        catch (Exception exception) when (exception is OpenXmlPackageException or InvalidDataException or XmlException or IOException or InvalidOperationException or FileFormatException or ArgumentException)
        {
            throw Invalid("The file is not a valid Excel (.xlsx) workbook.");
        }
    }

    private static List<SupplierRow> ReadSheet(SpreadsheetDocument document, int maxRows)
    {
        var workbook = document.WorkbookPart ?? throw Invalid("The file has no workbook.");
        var sheets = workbook.Workbook?.Sheets?.Elements<Sheet>().ToList() ?? [];
        var sheet = sheets.FirstOrDefault(candidate => string.Equals(candidate.Name?.Value, SheetName, StringComparison.OrdinalIgnoreCase)) ?? sheets.FirstOrDefault()
            ?? throw Invalid("The workbook has no sheets.");
        if (sheet.Id?.Value is not { } relationship || workbook.GetPartById(relationship) is not WorksheetPart part)
        {
            throw Invalid("The sheet could not be read.");
        }

        var shared = workbook.SharedStringTablePart?.SharedStringTable?.Elements<SharedStringItem>().Select(item => item.InnerText).ToList() ?? [];
        var rows = part.Worksheet?.GetFirstChild<SheetData>()?.Elements<Row>().ToList() ?? [];

        var headerIndex = rows.FindIndex(row => Cells(row, shared).Values.Any(value => !string.IsNullOrWhiteSpace(value)));
        if (headerIndex < 0)
        {
            throw Invalid("The file is empty: it needs a header row (name, type, country, taxId) and at least one supplier.");
        }

        var columns = MapHeader(Cells(rows[headerIndex], shared));
        var result = new List<SupplierRow>();
        for (var index = headerIndex + 1; index < rows.Count; index++)
        {
            var cells = Cells(rows[index], shared);
            string? Value(string column) => cells.TryGetValue(columns[column], out var text) && !string.IsNullOrWhiteSpace(text) ? text.Trim() : null;
            string? Optional(string column) => columns.ContainsKey(column) ? Value(column) : null;
            var row = new SupplierRow((int)(rows[index].RowIndex?.Value ?? (uint)(index + 1)), Value("name"), Value("type"), Value("country"), Value("taxid"),
                Optional("tradename"), Optional("documenttype"), Optional("thirdpartytype"), Optional("sector"));
            if (row.Name is null && row.Type is null && row.Country is null && row.TaxId is null)
            {
                continue;
            }

            if (result.Count >= maxRows)
            {
                throw new DomainException(RadarErrors.SupplierImportTooLarge, $"The file has more than {maxRows} suppliers. Split it into smaller files.");
            }

            result.Add(row);
        }

        if (result.Count == 0)
        {
            throw Invalid("The file has the header but no suppliers.");
        }

        return result;
    }

    private static Dictionary<string, int> MapHeader(Dictionary<int, string> header)
    {
        var wanted = Columns.ToDictionary(column => column.ToLowerInvariant(), column => column, StringComparer.Ordinal);
        var optional = OptionalColumns.Select(column => column.ToLowerInvariant()).ToHashSet(StringComparer.Ordinal);
        var found = new Dictionary<string, int>(StringComparer.Ordinal);
        var unknown = new List<string>();
        foreach (var (column, text) in header.OrderBy(entry => entry.Key))
        {
            var typed = HeaderKey(text);
            if (typed.Length == 0)
            {
                continue;
            }

            var key = HeaderAliases.GetValueOrDefault(typed, typed);
            if (!wanted.ContainsKey(key) && !optional.Contains(key))
            {
                unknown.Add(text.Trim());
            }
            else if (!found.TryAdd(key, column))
            {
                throw Invalid($"The column '{wanted.GetValueOrDefault(key, key)}' appears more than once in the header.");
            }
        }

        var missing = wanted.Where(entry => !found.ContainsKey(entry.Key)).Select(entry => entry.Value).ToList();
        if (missing.Count > 0 || unknown.Count > 0)
        {
            var problems = new List<string>();
            if (missing.Count > 0)
            {
                problems.Add($"missing columns: {string.Join(", ", missing)}");
            }

            if (unknown.Count > 0)
            {
                problems.Add($"unexpected columns: {string.Join(", ", unknown)}");
            }

            throw Invalid($"The header must have name, type, country and taxId (or razón social, tipo de persona, país and número de documento), plus the optional tradeName, documentType, thirdPartyType and sector ({string.Join("; ", problems)}).");
        }

        return found;
    }

    // Only letters, lower case and without accents: a header with or without accent, in any case, is the same column.
    private static string HeaderKey(string text) =>
        new([.. text.Normalize(NormalizationForm.FormD)
            .Where(c => char.IsLetter(c) && CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            .Select(char.ToLowerInvariant)]);

    private static Dictionary<int, string> Cells(Row row, List<string> shared)
    {
        var cells = new Dictionary<int, string>();
        var next = 0;
        foreach (var cell in row.Elements<Cell>())
        {
            var column = cell.CellReference?.Value is { } reference ? ColumnOf(reference) : next;
            next = column + 1;
            if (Text(cell, shared) is { } text)
            {
                cells[column] = text;
            }
        }

        return cells;
    }

    private static string? Text(Cell cell, List<string> shared)
    {
        var type = cell.DataType?.Value;
        if (type == CellValues.InlineString)
        {
            return cell.InlineString?.InnerText;
        }

        var raw = cell.CellValue?.Text;
        if (raw is null)
        {
            return null;
        }

        if (type == CellValues.SharedString)
        {
            return int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var index) && index < shared.Count ? shared[index] : null;
        }

        if (type is null || type == CellValues.Number)
        {
            // A tax id typed as a number: keep its digits instead of the scientific notation.
            if (double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && number == Math.Floor(number) && Math.Abs(number) < 1e15)
            {
                return number.ToString("0", CultureInfo.InvariantCulture);
            }
        }

        return raw;
    }

    private static int ColumnOf(string reference)
    {
        var column = 0;
        foreach (var letter in reference.TakeWhile(char.IsAsciiLetter))
        {
            column = (column * 26) + (char.ToUpperInvariant(letter) - 'A' + 1);
        }

        return column - 1;
    }

    private static void EnsureNotABomb(byte[] content)
    {
        using var archive = new ZipArchive(new MemoryStream(content, writable: false), ZipArchiveMode.Read);
        if (archive.Entries.Sum(entry => entry.Length) > MaxUncompressedBytes)
        {
            throw Invalid("The file is too large once uncompressed.");
        }
    }

    private static DomainException Invalid(string message) => new(RadarErrors.SupplierImportInvalid, message);
}
