namespace Radar.Api.Suppliers;

/// <summary>Settings of the supplier portfolio (<c>Radar:Suppliers</c>).</summary>
public sealed class SupplierOptions
{
    /// <summary>The configuration section.</summary>
    public const string SectionName = "Radar:Suppliers";

    /// <summary>Most data rows (the header excluded) an uploaded file may have.</summary>
    public int MaxImportRows { get; set; } = 2000;

    /// <summary>Largest uploaded file, in bytes.</summary>
    public int MaxImportFileBytes { get; set; } = 2 * 1024 * 1024;

    /// <summary>Most rows the Excel export of the inventory has.</summary>
    public int MaxExportRows { get; set; } = 50000;

    /// <summary>Most suppliers a single request may screen.</summary>
    public int MaxScreeningsPerRequest { get; set; } = 200;
}
