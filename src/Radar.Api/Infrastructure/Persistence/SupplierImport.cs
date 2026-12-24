namespace Radar.Api.Infrastructure.Persistence;

/// <summary>The record of one upload of an Excel file with suppliers: who, when and what happened to its rows.</summary>
public sealed class SupplierImport
{
    public Guid Id { get; set; }

    public Guid TenantId { get; set; }

    public required string RequestedBy { get; set; }

    public required string FileName { get; set; }

    public int TotalRows { get; set; }

    public int CreatedCount { get; set; }

    public int UpdatedCount { get; set; }

    /// <summary>Rows that already matched the stored supplier, so nothing changed.</summary>
    public int SkippedCount { get; set; }

    public int ErrorCount { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public List<SupplierImportError> Errors { get; set; } = [];
}
