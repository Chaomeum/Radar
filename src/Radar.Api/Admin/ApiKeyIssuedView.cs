namespace Radar.Api.Admin;

/// <summary>A newly issued API key: the only response that carries the secret.</summary>
/// <param name="Id">Id of the key record.</param>
/// <param name="KeyId">Public part of the key.</param>
/// <param name="Key">The complete key (<c>rdr_{keyId}_{secret}</c>); it is not shown again, so store it now.</param>
/// <param name="Roles">Roles the key grants.</param>
/// <param name="CreatedAt">When it was issued.</param>
/// <param name="ExpiresAt">When it stops being valid.</param>
public sealed record ApiKeyIssuedView(
    Guid Id,
    string KeyId,
    string Key,
    IReadOnlyList<string> Roles,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt);
