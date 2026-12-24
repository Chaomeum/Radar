using Radar.Contracts;

namespace Radar.Api.Infrastructure.Persistence;

/// <summary>A client of Radar. It owns its selection of sources and its screenings, results and evidences.</summary>
public sealed class Tenant
{
    public Guid Id { get; set; }

    public required string Code { get; set; }

    public required string Name { get; set; }

    public bool IsActive { get; set; } = true;

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>Changes on every update: the basis of the entity tag and of optimistic concurrency.</summary>
    public byte[] RowVersion { get; set; } = [];
}
