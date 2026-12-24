using Radar.Api.Domain.Screening;
using Radar.Contracts;

namespace Radar.Api.Screening;

/// <summary>The risk level of a subject or a screening: the highest severity of its findings.</summary>
public static class RiskLevels
{
    /// <summary><see cref="RiskLevel.None"/> when there are no findings or none has a severity.</summary>
    public static RiskLevel From(IEnumerable<string?> severities)
    {
        ArgumentNullException.ThrowIfNull(severities);
        return severities.Select(Severities.Rank).DefaultIfEmpty(0).Max() switch
        {
            >= 3 => RiskLevel.High,
            2 => RiskLevel.Medium,
            1 => RiskLevel.Low,
            _ => RiskLevel.None,
        };
    }
}
