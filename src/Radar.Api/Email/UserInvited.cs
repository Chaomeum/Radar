namespace Radar.Api.Email;

/// <summary>An administrator gave a person access to the portal.</summary>
/// <param name="UserId">The new user.</param>
/// <param name="Recipient">Address of the new user.</param>
/// <param name="DisplayName">Name of the new user.</param>
/// <param name="Role">Role granted (<c>Admin</c>, <c>Operator</c> or <c>Client</c>).</param>
public sealed record UserInvited(Guid UserId, string Recipient, string DisplayName, string Role) : IUserEmailEvent
{
    /// <inheritdoc />
    public string DedupKey => $"user-invited:{UserId:N}";
}
