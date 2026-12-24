namespace Radar.Api.Suppliers;

/// <summary>A row of an import that was rejected.</summary>
/// <param name="Row">Row of the sheet (the header is row 1).</param>
/// <param name="Field">The field at fault: name, type, country or taxId; null when the whole row is.</param>
/// <param name="Code">Stable code: NAME_INVALID, TYPE_INVALID, COUNTRY_INVALID, TAX_ID_INVALID or DUPLICATE_IN_FILE.</param>
/// <param name="Message">What is wrong, in English.</param>
public sealed record SupplierImportErrorView(int Row, string? Field, string Code, string Message);
