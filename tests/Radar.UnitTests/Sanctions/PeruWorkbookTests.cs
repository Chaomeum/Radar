using System.IO.Compression;
using System.Text;
using Radar.Sources.Peru;
using Radar.Sources.Sanctions;

namespace Radar.UnitTests.Sanctions;

public sealed class PeruWorkbookTests
{
    [Fact]
    public void contraloria_reads_officials_with_dni_and_sanction()
    {
        var book = Workbook(
            ["Título"],
            [string.Empty, "N°", "Nombres y Apellidos", "DNI"],
            [string.Empty, "1", "JUAN PEREZ DIAZ", "1234567", "7b muy grave", string.Empty, string.Empty, string.Empty, "Inhabilitación", "5 años", "R-1", "43365", "26/05/2028 (4)", "GOBIERNO REGIONAL"]);

        var entries = ContraloriaScraper.ParseWorkbook(book, "CGRANTIGUA", "https://example.test");

        var entry = Assert.Single(entries);
        Assert.Equal("JUAN PEREZ DIAZ", entry.PrimaryName);
        Assert.Contains("01234567", entry.Documents);
        Assert.Equal(new DateOnly(2018, 9, 22), entry.ListedOn);
        Assert.Contains("Inhabilitación – 5 años", entry.Programs);
    }

    [Fact]
    public void sunat_debt_reads_debtors_and_legal_representatives()
    {
        var debtors = Sheet(
            ["N°", "RUC", "RAZÓN SOCIAL"],
            ["1", "20100128218", "PETROPERU SA", "PETROPERU", "IPCN", "740146645"]);
        var representatives = Sheet(
            ["REPRESENTANTE", "CARGO", "DESDE", "RUC DEUDOR"],
            ["SACCHI GIURATO PAOLO", "GERENTE GENERAL", "43040", "20100039207", "RANSA", "-", "37087095"]);

        var entries = SunatDebtScraper.ParseWorkbook(Workbook(debtors, representatives), "https://example.test");

        Assert.Equal(2, entries.Count);
        Assert.Equal(SanctionsEntryKind.Entity, entries[0].Kind);
        Assert.Contains("20100128218", entries[0].Documents);
        Assert.Equal(SanctionsEntryKind.Individual, entries[1].Kind);
        Assert.Contains("RANSA", entries[1].Programs[0], StringComparison.Ordinal);
    }

    [Fact]
    public void contraloria_finds_the_file_link_by_law()
    {
        const string html = """<a href="https://cdn.gob.pe/f/1/x-l29622-al-10nov.XLSX?v=1">a</a><a href="https://cdn.gob.pe/f/2/x-l31288-al-10nov.XLSX?v=2">b</a>""";

        Assert.Equal("https://cdn.gob.pe/f/2/x-l31288-al-10nov.XLSX?v=2", ContraloriaScraper.FindFileUrl(html, "l31288"));
        Assert.Null(ContraloriaScraper.FindFileUrl(html, "otra"));
    }

    private static string[][] Sheet(params string[][] rows) => rows;

    private static byte[] Workbook(params string[][][] sheets) => Build(sheets);

    private static byte[] Workbook(params string[][] rows) => Build([rows]);

    private static byte[] Build(string[][][] sheets)
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            for (var index = 0; index < sheets.Length; index++)
            {
                using var writer = new StreamWriter(zip.CreateEntry($"xl/worksheets/sheet{index + 1}.xml").Open(), new UTF8Encoding(false));
                writer.Write("""<worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><sheetData>""");
                for (var r = 0; r < sheets[index].Length; r++)
                {
                    writer.Write($"<row r=\"{r + 1}\">");
                    for (var c = 0; c < sheets[index][r].Length; c++)
                    {
                        if (sheets[index][r][c].Length > 0)
                        {
                            writer.Write($"<c r=\"{(char)('A' + c)}{r + 1}\" t=\"inlineStr\"><is><t>{System.Security.SecurityElement.Escape(sheets[index][r][c])}</t></is></c>");
                        }
                    }

                    writer.Write("</row>");
                }

                writer.Write("</sheetData></worksheet>");
            }
        }

        return stream.ToArray();
    }
}
