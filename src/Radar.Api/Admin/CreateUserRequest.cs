namespace Radar.Api.Admin;

/// <summary>A person invited to the portal.</summary>
public sealed class CreateUserRequest
{
    /// <summary>Email of the EY account used to sign in (the one in its Entra ID account).</summary>
    public string? Email { get; init; }

    /// <summary>Display name.</summary>
    public string? DisplayName { get; init; }

    /// <summary>
    /// Role: <c>Admin</c> (everything, including administration), <c>Operator</c> (searches and reads, for any client) or
    /// <c>Client</c> (a person of a client company: only its own clients, read-only sources, no administration).
    /// </summary>
    public string? Role { get; init; }

    /// <summary>Codes of the clients the user is bound to; required (at least one) for <c>Client</c> and ignored for the other roles.</summary>
    public IReadOnlyList<string>? Tenants { get; init; }
}
