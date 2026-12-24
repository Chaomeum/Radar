namespace Radar.Api.Domain.Suppliers;

/// <summary>State of a supplier in the portfolio of a client.</summary>
public enum SupplierStatus
{
    /// <summary>Part of the portfolio: it is listed by default and can be screened.</summary>
    Active,

    /// <summary>Kept for history but out of the portfolio: hidden by default and never screened in bulk.</summary>
    Archived,
}
