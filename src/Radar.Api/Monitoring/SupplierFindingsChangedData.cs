namespace Radar.Api.Monitoring;

/// <summary>Body of the <c>supplier.findings.changed</c> webhook event.</summary>
/// <param name="RunId">Id of the monitoring run.</param>
/// <param name="Supplier">The supplier and what changed.</param>
public sealed record SupplierFindingsChangedData(Guid RunId, SupplierChangeSummary Supplier);
