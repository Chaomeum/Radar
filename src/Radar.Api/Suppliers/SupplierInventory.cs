namespace Radar.Api.Suppliers;

/// <summary>The inventory data of a third party, validated and normalized; none of it takes part in a screening.</summary>
/// <param name="TradeName">Commercial name, or null.</param>
/// <param name="DocumentType">Declared document type code (RUC, DNI, ...), or null.</param>
/// <param name="ThirdPartyType">One of <see cref="ThirdPartyTypes.All"/>, or null.</param>
/// <param name="Sector">One of <see cref="ThirdPartySectors.All"/>, or null.</param>
public sealed record SupplierInventory(string? TradeName, string? DocumentType, string? ThirdPartyType, string? Sector);
