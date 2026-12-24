namespace Radar.Api.Admin;

/// <summary>Who is signed in to the portal.</summary>
/// <param name="Email">Email.</param>
/// <param name="DisplayName">Display name.</param>
/// <param name="Role">Admin or Operator; null if the caller is an application.</param>
/// <param name="Roles">Radar roles it has.</param>
/// <param name="Tenants">Codes of the clients the user is bound to (only for the <c>Client</c> role; empty otherwise).</param>
public sealed record MeView(string? Email, string? DisplayName, string? Role, IReadOnlyList<string> Roles, IReadOnlyList<string> Tenants);
