using Radar.Api.Domain.Monitoring;

namespace Radar.Api.Infrastructure.Persistence;

/// <summary>A supplier in the scope of a monitoring run that the run did not screen, and why.</summary>
public sealed class MonitoringRunExclusion
{
    public Guid Id { get; set; }

    public Guid TenantId { get; set; }

    public Guid MonitoringRunId { get; set; }

    public Guid SupplierId { get; set; }

    public MonitoringExclusionReason Reason { get; set; }

    /// <summary>The run whose supplier change caused the deduplication; null when the supplier was over the limit.</summary>
    public Guid? CoveredByRunId { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}
