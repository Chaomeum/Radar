namespace Radar.Api.Infrastructure.Persistence;

/// <summary>A row of an import that was rejected, with the field at fault and a stable code.</summary>
public sealed class SupplierImportError
{
    public Guid Id { get; set; }

    public Guid TenantId { get; set; }

    public Guid SupplierImportId { get; set; }

    /// <summary>Row of the sheet (the header is row 1).</summary>
    public int RowNumber { get; set; }

    public string? Field { get; set; }

    public required string Code { get; set; }

    public required string Message { get; set; }
}
