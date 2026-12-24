using Radar.Contracts;

namespace Radar.Api.Infrastructure.Persistence;

/// <summary>A term (and its synonyms, one per row) that points to a category, by language.</summary>
public sealed class RiskTerm
{
    public int Id { get; set; }

    public Guid RiskCategoryId { get; set; }

    public required string Language { get; set; }

    public required string Term { get; set; }
}
