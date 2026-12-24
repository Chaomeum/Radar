using Radar.Api.Domain.Screening;
using Radar.Contracts;

namespace Radar.Api.Infrastructure.Persistence;

/// <summary>A person or company searched by a tenant, identified by type, country, tax id and normalized name.</summary>
public sealed class Subject
{
    public Guid Id { get; set; }

    public Guid TenantId { get; set; }

    public SubjectType SubjectType { get; set; }

    public string? Country { get; set; }

    public string? TaxId { get; set; }

    /// <summary>Kind of document <see cref="TaxId"/> holds (RUC, DNI…), as the caller declared it; null when it did not.</summary>
    public string? TaxIdType { get; set; }

    public required string FullName { get; set; }

    public required string NormalizedName { get; set; }

    /// <summary>SHA-256 (hex) of type, country, tax id and normalized name; unique by tenant.</summary>
    public required string SubjectKey { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}
