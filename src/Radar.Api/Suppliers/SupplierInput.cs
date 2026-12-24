using Radar.Contracts;

namespace Radar.Api.Suppliers;

/// <summary>A validated and normalized supplier.</summary>
/// <param name="Name">Name with its whitespace collapsed.</param>
/// <param name="NormalizedName">Name without accents, case or legal form, to tell suppliers apart.</param>
/// <param name="Type">Company or Person.</param>
/// <param name="Country">ISO 3166-1 alpha-2 code.</param>
/// <param name="TaxId">Tax id without separators, or null.</param>
/// <param name="Key">Identity within the client: see <see cref="SupplierRules.Key"/>.</param>
/// <param name="Inventory">Inventory data; null when none was given.</param>
public sealed record SupplierInput(string Name, string NormalizedName, SubjectType Type, string Country, string? TaxId, string Key, SupplierInventory? Inventory = null);
