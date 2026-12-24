namespace Radar.Api.Suppliers;

/// <summary>A data row of the uploaded sheet, as text.</summary>
/// <param name="Number">Row of the sheet (the header is row 1).</param>
/// <param name="Name">Name cell.</param>
/// <param name="Type">Type cell.</param>
/// <param name="Country">Country cell.</param>
/// <param name="TaxId">Tax id cell.</param>
/// <param name="TradeName">Commercial name cell, if the sheet has the column.</param>
/// <param name="DocumentType">Document type cell, if the sheet has the column.</param>
/// <param name="ThirdPartyType">Third party type cell, if the sheet has the column.</param>
/// <param name="Sector">Sector cell, if the sheet has the column.</param>
public sealed record SupplierRow(int Number, string? Name, string? Type, string? Country, string? TaxId, string? TradeName = null, string? DocumentType = null, string? ThirdPartyType = null, string? Sector = null);
