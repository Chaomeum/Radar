using Radar.Contracts;

namespace Radar.Api.Suppliers;

/// <summary>Body of <c>POST /api/v1/suppliers</c> and <c>PUT /api/v1/suppliers/{id}</c>: the four parameters of a screening plus optional inventory data.</summary>
public sealed record SupplierRequest
{
    /// <summary>Full name of the person, or business name of the company.</summary>
    public string? Name { get; init; }

    /// <summary><c>Company</c> or <c>Person</c>.</summary>
    public SubjectType? Type { get; init; }

    /// <summary>Country: ISO 3166-1 alpha-2 code (<c>PE</c>), alpha-3 code (<c>PER</c>) or name; it is stored as alpha-2.</summary>
    public string? Country { get; init; }

    /// <summary>Tax id (RUC, NIF, RUT or another national id). Optional.</summary>
    public string? TaxId { get; init; }

    /// <summary>Commercial name. Optional; inventory data, it does not take part in a screening.</summary>
    public string? TradeName { get; init; }

    /// <summary>Declared document type code (for example RUC, DNI or NIT). Optional.</summary>
    public string? DocumentType { get; init; }

    /// <summary>Kind of third party: <c>Supplier</c>, <c>Customer</c>, <c>Partner</c> or <c>Other</c>. Optional.</summary>
    public string? ThirdPartyType { get; init; }

    /// <summary>Sector, one of the catalogue (<c>Mining</c>, <c>Commerce</c>, ... <c>Other</c>). Optional.</summary>
    public string? Sector { get; init; }
}
