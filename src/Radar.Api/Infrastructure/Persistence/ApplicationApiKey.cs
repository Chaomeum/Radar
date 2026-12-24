namespace Radar.Api.Infrastructure.Persistence;

/// <summary>An API key issued for an application (ADR 0013). Only the SHA-256 of the key is stored, never the key.</summary>
public sealed class ApplicationApiKey
{
    public Guid Id { get; set; }

    public Guid ApplicationId { get; set; }

    /// <summary>The public part of the key (<c>rdr_{KeyId}_{secret}</c>).</summary>
    public required string KeyId { get; set; }

    /// <summary>Lowercase hexadecimal SHA-256 of the complete key.</summary>
    public required string KeyHash { get; set; }

    /// <summary>Roles the key grants, separated by commas.</summary>
    public required string Roles { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public required string CreatedBy { get; set; }

    public DateTimeOffset ExpiresAt { get; set; }

    public DateTimeOffset? RevokedAt { get; set; }

    public string? RevokedBy { get; set; }

    public DateTimeOffset? LastUsedAt { get; set; }
}
