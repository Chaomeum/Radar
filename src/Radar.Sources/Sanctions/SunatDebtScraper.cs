using System.Globalization;
using Microsoft.Extensions.Logging;
using Radar.Contracts;
using Radar.Sources.Peru;

namespace Radar.Sources.Sanctions;

/// <summary>SUNAT's list of the taxpayers with the largest enforceable debt in coercive collection, and their legal representatives, from the XLSM SUNAT publishes.</summary>
/// <remarks>Settings: <c>listUrl</c> and <c>detailsUrl</c>. Sheet 1 has the debtors (by RUC); sheet 2 their representatives (by name).</remarks>
public sealed class SunatDebtScraper(IHttpClientFactory httpClientFactory, TimeProvider timeProvider, ILogger<SunatDebtScraper> logger)
    : SanctionsListScraper(Code, "SUNAT – Largest debtors in coercive collection", httpClientFactory, timeProvider, logger)
{
    public const string Code = "SUNATCOACT";
    public const string DefaultUrl = "https://www.sunat.gob.pe/padronesnotificaciones/deudaExigibleControlDeuda/pgdt-Deuda.xlsm";
    public const string DefaultDetailsUrl = "https://www.gob.pe/institucion/sunat/informes-publicaciones/5642889-listado-de-principales-contribuyentes-con-mayor-deuda-exigible-en-cobranza-coactiva-incluye-informacion-de-sus-representantes-legales";

    protected override async Task<SanctionsList> LoadAsync(HttpClient client, SourceSettings settings, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var url = settings.GetString("listUrl", DefaultUrl);
        var detailsUrl = settings.GetString("detailsUrl", DefaultDetailsUrl);
        var file = await SourceHttp.GetBytesAsync(client, new Uri(url), ListName, cancellationToken);
        var entries = Parse(() => ParseWorkbook(file.Content, detailsUrl));
        return BuildList(url, file.LastModified, entries);
    }

    internal static List<SanctionsEntry> ParseWorkbook(byte[] workbook, string detailsUrl)
    {
        var entries = new List<SanctionsEntry>();
        foreach (var row in XlsxReader.ReadSheet(workbook, 1))
        {
            var ruc = Cell(row, 1);
            if (!IsRuc(ruc) || !int.TryParse(Cell(row, 0), out var number))
            {
                continue;
            }

            var name = Cell(row, 2);
            entries.Add(new SanctionsEntry
            {
                ListCode = Code,
                EntryId = $"D-{number}",
                PrimaryName = name,
                Kind = ruc.StartsWith("10", StringComparison.Ordinal) ? SanctionsEntryKind.Individual : SanctionsEntryKind.Entity,
                Aliases = Cell(row, 3) is { Length: > 1 } tradeName ? [tradeName] : [],
                Programs = [$"Enforceable debt in coercive collection: S/ {Amount(Cell(row, 5))}"],
                Remarks = $"SUNAT office: {Cell(row, 4)}.",
                Documents = [ruc],
                DetailsUrl = detailsUrl,
            });
        }

        var index = 0;
        foreach (var row in XlsxReader.ReadSheet(workbook, 2))
        {
            var debtorRuc = Cell(row, 3);
            var name = Cell(row, 0);
            if (!IsRuc(debtorRuc) || name.Length == 0)
            {
                continue;
            }

            entries.Add(new SanctionsEntry
            {
                ListCode = Code,
                EntryId = $"R-{++index}",
                PrimaryName = name,
                Kind = SanctionsEntryKind.Individual,
                Programs = [$"Legal representative ({Cell(row, 1)}) of {Cell(row, 4)} (RUC {debtorRuc}), with enforceable debt of S/ {Amount(Cell(row, 6))}"],
                DetailsUrl = detailsUrl,
            });
        }

        return entries;
    }

    private static bool IsRuc(string value) => value.Length == 11 && value.All(char.IsAsciiDigit);

    private static string Amount(string value) =>
        decimal.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var amount) ? amount.ToString("N0", CultureInfo.InvariantCulture) : value;

    private static string Cell(IReadOnlyList<string> row, int index) => index < row.Count ? row[index].Trim() : string.Empty;
}
