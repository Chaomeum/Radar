namespace Radar.Api.Admin;

/// <summary>An API key of an application; it never carries the secret nor its hash.</summary>
/// <param name="Id">Id of the key record.</param>
/// <param name="KeyId">Public part of the key.</param>
/// <param name="Roles">Roles the key grants.</param>
/// <param name="Status"><c>Active</c>, <c>Expired</c> or <c>Revoked</c>.</param>
/// <param name="CreatedAt">When it was issued.</param>
/// <param name="CreatedBy">Who issued it.</param>
/// <param name="ExpiresAt">When it stops being valid.</param>
/// <param name="RevokedAt">When it was revoked; null if it was not.</param>
/// <param name="RevokedBy">Who revoked it; null if it was not.</param>
/// <param name="LastUsedAt">When it last authenticated a request; null if never.</param>
public sealed record ApiKeyView(
    Guid Id,
    string KeyId,
    IReadOnlyList<string> Roles,
    string Status,
    DateTimeOffset CreatedAt,
    string CreatedBy,
    DateTimeOffset ExpiresAt,
    DateTimeOffset? RevokedAt,
    string? RevokedBy,
    DateTimeOffset? LastUsedAt);
