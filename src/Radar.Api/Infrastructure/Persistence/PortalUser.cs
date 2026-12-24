namespace Radar.Api.Infrastructure.Persistence;

/// <summary>A person of EY who signs in to the portal with Entra ID. Nobody enters without a row here.</summary>
public sealed class PortalUser
{
    public Guid Id { get; set; }

    /// <summary>Lowercase email; the invitation. Matches the email of the Entra token the first time the user signs in.</summary>
    public required string Email { get; set; }

    public required string DisplayName { get; set; }

    /// <summary>Object id (<c>oid</c>) of the Entra account; linked on the first sign-in and the only thing that counts afterwards.</summary>
    public string? EntraObjectId { get; set; }

    /// <summary>Admin or Operator, see <see cref="Radar.Api.Infrastructure.Security.PortalRoles"/>.</summary>
    public required string Role { get; set; }

    public bool IsActive { get; set; } = true;

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>Changes on every update: the basis of the entity tag and of optimistic concurrency.</summary>
    public byte[] RowVersion { get; set; } = [];

    public DateTimeOffset? LastLoginAt { get; set; }
}
