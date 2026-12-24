using Radar.Api.Domain.Screening;
using Radar.Api.Domain.Suppliers;

namespace Radar.Api.Suppliers;

/// <summary>The filters of the list of suppliers.</summary>
/// <param name="Query">Text contained in the name or the tax id.</param>
/// <param name="Status">Only suppliers with this status; null for every status.</param>
/// <param name="HasFindings">True: only those whose latest screening found something; false: only those that have none.</param>
/// <param name="Country">Only suppliers of this ISO country code.</param>
/// <param name="DocumentType">Only suppliers with this declared document type.</param>
/// <param name="ThirdPartyType">Only suppliers of this kind of third party.</param>
/// <param name="Sector">Only suppliers of this sector.</param>
/// <param name="RiskLevel">Only suppliers whose latest screening has this risk level.</param>
public sealed record SupplierFilter(
    string? Query,
    SupplierStatus? Status,
    bool? HasFindings,
    string? Country = null,
    string? DocumentType = null,
    string? ThirdPartyType = null,
    string? Sector = null,
    RiskLevel? RiskLevel = null);
