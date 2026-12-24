namespace Radar.Api.Suppliers;

/// <summary>The result of an upload of suppliers.</summary>
/// <param name="Id">Id of the import.</param>
/// <param name="FileName">Name of the uploaded file.</param>
/// <param name="RequestedBy">Who uploaded it.</param>
/// <param name="CreatedAt">When it was uploaded.</param>
/// <param name="TotalRows">Data rows read.</param>
/// <param name="Created">Suppliers added.</param>
/// <param name="Updated">Existing suppliers that changed (or came back from Archived).</param>
/// <param name="Skipped">Rows that matched a supplier that was already stored, so nothing changed.</param>
/// <param name="ErrorCount">Rows rejected.</param>
/// <param name="Errors">The rejected rows; empty in the list of imports.</param>
public sealed record SupplierImportView(
    Guid Id,
    string FileName,
    string RequestedBy,
    DateTimeOffset CreatedAt,
    int TotalRows,
    int Created,
    int Updated,
    int Skipped,
    int ErrorCount,
    IReadOnlyList<SupplierImportErrorView> Errors);
