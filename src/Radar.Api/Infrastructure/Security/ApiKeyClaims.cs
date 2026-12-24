using System.Security.Claims;

namespace Radar.Api.Infrastructure.Security;

/// <summary>Names of the API-key scheme and of the claims its identity carries.</summary>
public static class ApiKeyClaims
{
    /// <summary>Authentication scheme (and authentication type of the identity) of an API key.</summary>
    public const string SchemeName = "RadarApiKey";

    /// <summary>Claim with the public id of the key.</summary>
    public const string KeyIdClaim = "radar_api_key_id";

    /// <summary>Claim with the id of the application the key belongs to.</summary>
    public const string ApplicationIdClaim = "radar_api_key_application_id";

    /// <summary>Whether the caller signed in with an API key.</summary>
    /// <param name="user">The caller.</param>
    /// <returns>True for an identity of the API-key scheme.</returns>
    public static bool IsApiKey(ClaimsPrincipal user)
    {
        ArgumentNullException.ThrowIfNull(user);
        return user.Identities.Any(identity => identity.IsAuthenticated && identity.AuthenticationType == SchemeName);
    }
}
