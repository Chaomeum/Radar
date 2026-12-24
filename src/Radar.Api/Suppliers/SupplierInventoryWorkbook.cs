using Radar.Api.Domain.Suppliers;
using Radar.Api.Infrastructure.Excel;
using Radar.Api.Reports;
using Radar.Api.Screening;

namespace Radar.Api.Suppliers;

/// <summary>Builds the Excel export of the inventory of third parties, with Spanish headers.</summary>
public static class SupplierInventoryWorkbook
{
    /// <summary>The file name the export is downloaded as.</summary>
    public const string FileName = "inventario-terceros.xlsx";

    /// <summary>The header of the sheet.</summary>
    public static readonly IReadOnlyList<string> Headers =
    [
        "Razón social", "Nombre comercial", "País", "Tipo de documento", "Número de documento", "Tipo de tercero", "Sector",
        "Estado de la relación", "N.° de coincidencias", "Nivel de riesgo", "Frecuencia de revisión", "Fecha de la última actualización",
    ];

    /// <summary>Builds the workbook.</summary>
    /// <param name="suppliers">The suppliers, already filtered and capped.</param>
    public static byte[] Build(IReadOnlyList<SupplierView> suppliers)
    {
        ArgumentNullException.ThrowIfNull(suppliers);
        return TabularWorkbook.Build("Terceros", Headers, suppliers.Select(Row));
    }

    private static IReadOnlyList<string> Row(SupplierView supplier) =>
    [
        supplier.Name,
        supplier.TradeName ?? string.Empty,
        CountryName(supplier.Country),
        supplier.DocumentType ?? string.Empty,
        supplier.TaxId ?? string.Empty,
        supplier.ThirdPartyType is { } kind ? ThirdPartyTypes.Label(kind) : string.Empty,
        supplier.Sector is { } sector ? ThirdPartySectors.Label(sector) : string.Empty,
        supplier.Status == SupplierStatus.Active ? "Activo" : "Inactivo",
        supplier.MatchCount?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty,
        supplier.LastResult?.RiskLevel is { } risk ? ReportLabels.Risk(risk) : "Sin búsqueda",
        supplier.ReviewFrequency ?? string.Empty,
        ReportLabels.Moment(supplier.LastResult?.ScreenedAt is { } at && at > supplier.UpdatedAt ? at : supplier.UpdatedAt),
    ];

    private static string CountryName(string code) => CountryResolver.Countries.FirstOrDefault(country => country.Code == code).Name ?? code;
}
