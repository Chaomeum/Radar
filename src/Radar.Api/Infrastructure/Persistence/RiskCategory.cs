using Radar.Contracts;

namespace Radar.Api.Infrastructure.Persistence;

/// <summary>A category of the EY risk mapping (1 to 14), shared by both classifiers.</summary>
public sealed class RiskCategory
{
    public Guid Id { get; set; }

    public int Number { get; set; }

    public required string Code { get; set; }

    public required string Name { get; set; }

    public required string Definition { get; set; }

    public required string DefaultSeverity { get; set; }

    public List<RiskTerm> Terms { get; set; } = [];
}
