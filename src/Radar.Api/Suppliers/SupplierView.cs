using Radar.Api.Domain.Suppliers;
using Radar.Contracts;

namespace Radar.Api.Suppliers;

/// <summary>A supplier of the portfolio of the client.</summary>
/// <param name="Id">Id of the supplier.</param>
/// <param name="Name">Name of the person or company.</param>
/// <param name="Type">Company or Person.</param>
/// <param name="Country">ISO 3166-1 alpha-2 code.</param>
/// <param name="TaxId">Tax id, if it has one.</param>
/// <param name="Status">Active or Archived.</param>
/// <param name="LastResult">Summary of its latest screening; null if it was never screened.</param>
/// <param name="TradeName">Commercial name, if any.</param>
/// <param name="DocumentType">Declared document type, if any.</param>
/// <param name="ThirdPartyType">Supplier, Customer, Partner or Other, if declared.</param>
/// <param name="Sector">Sector of the catalogue, if declared.</param>
/// <param name="MatchCount">Total matches of the latest finished screening; null until one finishes.</param>
/// <param name="CreatedAt">When it was added.</param>
/// <param name="UpdatedAt">When it last changed.</param>
/// <param name="ReviewFrequency">How often the client reviews its third parties, in Spanish (from its monitoring settings).</param>
public sealed record SupplierView(
    Guid Id,
    string Name,
    SubjectType Type,
    string Country,
    string? TaxId,
    SupplierStatus Status,
    SupplierLastResult? LastResult,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    string? TradeName = null,
    string? DocumentType = null,
    string? ThirdPartyType = null,
    string? Sector = null,
    int? MatchCount = null,
    string? ReviewFrequency = null);
