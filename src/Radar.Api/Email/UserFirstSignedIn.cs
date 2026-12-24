namespace Radar.Api.Email;

/// <summary>A person signed in to the portal for the first time and their Entra account was linked to their user.</summary>
/// <param name="UserId">The user.</param>
/// <param name="Recipient">Address of the user.</param>
/// <param name="DisplayName">Name of the user.</param>
/// <param name="Role">Role of the user (<c>Admin</c>, <c>Operator</c> or <c>Client</c>).</param>
/// <param name="SignedInAt">Instant of the first sign-in.</param>
public sealed record UserFirstSignedIn(Guid UserId, string Recipient, string DisplayName, string Role, DateTimeOffset SignedInAt) : IUserEmailEvent
{
    /// <inheritdoc />
    public string DedupKey => $"user-first-sign-in:{UserId:N}";
}
