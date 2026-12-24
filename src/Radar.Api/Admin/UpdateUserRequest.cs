namespace Radar.Api.Admin;

/// <summary>Changes to a user; a field that is omitted keeps its value.</summary>
public sealed class UpdateUserRequest
{
    /// <summary>New display name.</summary>
    public string? DisplayName { get; init; }

    /// <summary>New role: <c>Admin</c>, <c>Operator</c> or <c>Client</c>.</summary>
    public string? Role { get; init; }

    /// <summary>Replaces the clients a <c>Client</c> user is bound to (codes); omitted keeps them.</summary>
    public IReadOnlyList<string>? Tenants { get; init; }

    /// <summary>Activates or deactivates the user; a deactivated user can no longer sign in.</summary>
    public bool? IsActive { get; init; }
}
