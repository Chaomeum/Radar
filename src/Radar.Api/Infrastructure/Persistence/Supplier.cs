using Radar.Api.Domain.Screening;
using Radar.Api.Domain.Suppliers;
using Radar.Contracts;

namespace Radar.Api.Infrastructure.Persistence;

/// <summary>A supplier in the portfolio of a client (tenant): the four parameters of a screening plus the summary of its latest one.</summary>
public sealed class Supplier
{
    public Guid Id { get; set; }

    public Guid TenantId { get; set; }

    public required string Name { get; set; }

    public required string NormalizedName { get; set; }

    public SubjectType SupplierType { get; set; }

    /// <summary>ISO 3166-1 alpha-2 code.</summary>
    public required string Country { get; set; }

    public string? TaxId { get; set; }

    /// <summary>SHA-256 (hex) of country and tax id, or of country, type and normalized name when there is no tax id; unique by tenant.</summary>
    public required string SupplierKey { get; set; }

    public SupplierStatus Status { get; set; }

    public Guid? LastScreeningId { get; set; }

    public ScreeningStatus? LastScreeningStatus { get; set; }

    /// <summary>Highest severity of the findings of the latest screening; null until it completes.</summary>
    public RiskLevel? LastRiskLevel { get; set; }

    public DateTimeOffset? LastScreenedAt { get; set; }

    /// <summary>Commercial name, if different from <see cref="Name"/> (the legal name).</summary>
    public string? TradeName { get; set; }

    /// <summary>Declared document type (RUC, DNI, ...); informative, screenings search by <see cref="TaxId"/>.</summary>
    public string? DocumentType { get; set; }

    /// <summary>Kind of third party: Supplier, Customer, Partner or Other.</summary>
    public string? ThirdPartyType { get; set; }

    /// <summary>Sector from the catalogue of <c>ThirdPartySectors</c>.</summary>
    public string? Sector { get; set; }

    /// <summary>Total matches of the latest finished screening; null until it finishes.</summary>
    public int? LastMatchCount { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}
