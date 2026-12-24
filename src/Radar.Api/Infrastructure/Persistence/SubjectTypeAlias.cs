using Radar.Contracts;

namespace Radar.Api.Infrastructure.Persistence;

/// <summary>A value integrators may send as the subject type, mapped to Company or Person at the edge of the API.</summary>
public sealed class SubjectTypeAlias
{
    public Guid Id { get; set; }

    /// <summary>The alias as the administrator typed it, trimmed.</summary>
    public required string Alias { get; set; }

    /// <summary>The lenient comparison key of <see cref="Alias"/>; unique.</summary>
    public required string NormalizedAlias { get; set; }

    public SubjectType SubjectType { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}
