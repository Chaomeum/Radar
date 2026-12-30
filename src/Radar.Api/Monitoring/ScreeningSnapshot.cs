using Radar.Api.Domain.Screening;
using Radar.Contracts;

namespace Radar.Api.Monitoring;

/// <summary>The findings of a screening and its highest severity, as the finalizer compares them.</summary>
/// <param name="Snapshot">The findings and the sources that answered.</param>
/// <param name="Risk">Highest severity among the findings.</param>
/// <param name="PolicyKey">Policy of a verifiable screening, or null when unavailable.</param>
internal sealed record ScreeningSnapshot(FindingsSnapshot Snapshot, RiskLevel Risk, string? PolicyKey);
