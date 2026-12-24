using System.IO.Compression;
using System.Xml;

namespace Radar.Sources.Peru;

/// <summary>Minimal reader of .xlsx/.xlsm workbooks: rows of a sheet as text cells indexed by column (A = 0). No formulas, styles or dates; those stay as the stored serial number.</summary>
public static class XlsxReader
{
    public static IReadOnlyList<IReadOnlyList<string>> ReadSheet(byte[] workbook, int sheetNumber)
    {
        ArgumentNullException.ThrowIfNull(workbook);
        using var zip = new ZipArchive(new MemoryStream(workbook), ZipArchiveMode.Read);
        var strings = ReadSharedStrings(zip);
        var entry = zip.GetEntry($"xl/worksheets/sheet{sheetNumber}.xml")
            ?? throw new FormatException($"The workbook has no sheet {sheetNumber}.");

        var rows = new List<IReadOnlyList<string>>();
        using var reader = XmlReader.Create(entry.Open(), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit });
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.Element && reader.LocalName == "row")
            {
                rows.Add(ReadRow(reader.ReadSubtree(), strings));
            }
        }

        return rows;
    }

    /// <summary>Converts an Excel serial date (as stored in the cell) into a date.</summary>
    public static DateOnly? ToDate(string? serial) =>
        double.TryParse(serial, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var days) && days is > 1 and < 80000
            ? DateOnly.FromDateTime(new DateTime(1899, 12, 30).AddDays(days))
            : null;

    private static List<string> ReadRow(XmlReader row, List<string> strings)
    {
        var cells = new List<string>();
        while (row.Read())
        {
            if (row.NodeType != XmlNodeType.Element || row.LocalName != "c")
            {
                continue;
            }

            var column = ColumnIndex(row.GetAttribute("r"));
            var type = row.GetAttribute("t");
            string value = string.Empty;
            using (var cell = row.ReadSubtree())
            {
                while (cell.Read())
                {
                    if (cell.NodeType != XmlNodeType.Element)
                    {
                        continue;
                    }

                    if (cell.LocalName == "v")
                    {
                        var raw = cell.ReadElementContentAsString();
                        value = type == "s" && int.TryParse(raw, out var index) && index < strings.Count ? strings[index] : raw;
                    }
                    else if (cell.LocalName == "t" && type == "inlineStr")
                    {
                        value = cell.ReadElementContentAsString();
                    }
                }
            }

            while (cells.Count <= column)
            {
                cells.Add(string.Empty);
            }

            cells[column] = value;
        }

        return cells;
    }

    private static List<string> ReadSharedStrings(ZipArchive zip)
    {
        var strings = new List<string>();
        var entry = zip.GetEntry("xl/sharedStrings.xml");
        if (entry is null)
        {
            return strings;
        }

        using var reader = XmlReader.Create(entry.Open(), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit });
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.Element && reader.LocalName == "si")
            {
                var text = new System.Text.StringBuilder();
                using var item = reader.ReadSubtree();
                while (item.Read())
                {
                    if (item.NodeType == XmlNodeType.Element && item.LocalName == "t")
                    {
                        text.Append(item.ReadElementContentAsString());
                    }
                }

                strings.Add(text.ToString());
            }
        }

        return strings;
    }

    private static int ColumnIndex(string? reference)
    {
        var index = 0;
        foreach (var letter in reference ?? string.Empty)
        {
            if (!char.IsAsciiLetter(letter))
            {
                break;
            }

            index = (index * 26) + (char.ToUpperInvariant(letter) - 'A' + 1);
        }

        return Math.Max(0, index - 1);
    }
}
