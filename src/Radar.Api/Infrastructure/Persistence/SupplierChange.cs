using Radar.Api.Domain.Monitoring;
using Radar.Api.Domain.Screening;
using Radar.Contracts;

namespace Radar.Api.Infrastructure.Persistence;

/// <summary>What changed for one supplier in a monitoring run, compared with its previous completed screening.</summary>
public sealed class SupplierChange
{
    public Guid Id { get; set; }

    public Guid TenantId { get; set; }

    public Guid MonitoringRunId { get; set; }

    public Guid SupplierId { get; set; }

    public required string SupplierName { get; set; }

    /// <summary>The screening of the run; null when it could not be requested.</summary>
    public Guid? ScreeningId { get; set; }

    public Guid? PreviousScreeningId { get; set; }

    public SupplierChangeKind ChangeKind { get; set; }

    public RiskLevel? PreviousRiskLevel { get; set; }

    public RiskLevel? RiskLevel { get; set; }

    public int NewCount { get; set; }

    public int ResolvedCount { get; set; }

    public int SeverityIncreasedCount { get; set; }

    /// <summary>JSON array with the findings that changed (at most a few dozens).</summary>
    public string? Details { get; set; }

    public string? ErrorCode { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}
