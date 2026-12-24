namespace Radar.Api.Admin;

/// <summary>A user of the portal.</summary>
/// <param name="Id">User id.</param>
/// <param name="Email">Email used to sign in.</param>
/// <param name="DisplayName">Display name.</param>
/// <param name="Role">Admin, Operator or Client.</param>
/// <param name="IsActive">Whether the user can sign in.</param>
/// <param name="CreatedAt">When the user was invited.</param>
/// <param name="LastLoginAt">Last sign-in; null if the user has not signed in yet.</param>
/// <param name="Tenants">Codes of the clients a <c>Client</c> user is bound to; empty for Admin and Operator.</param>
/// <param name="Version">Version of the record: the same value as the <c>ETag</c> header; send it back in <c>If-Match</c> to avoid overwriting another change.</param>
public sealed record UserView(Guid Id, string Email, string DisplayName, string Role, bool IsActive, DateTimeOffset CreatedAt, DateTimeOffset? LastLoginAt, IReadOnlyList<string> Tenants, string Version);
