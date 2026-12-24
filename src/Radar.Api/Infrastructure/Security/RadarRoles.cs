using System.Security.Claims;

namespace Radar.Api.Infrastructure.Security;

/// <summary>The app roles of Radar, granted to each application in its Entra ID app registration.</summary>
public static class RadarRoles
{
    /// <summary>Request screenings.</summary>
    public const string ScreeningsCreate = "Screenings.Create";

    /// <summary>Read screenings, results and evidences.</summary>
    public const string ScreeningsRead = "Screenings.Read";

    /// <summary>Choose the sources of the tenant.</summary>
    public const string SourcesSelect = "Sources.Select";

    /// <summary>Change the catalog of sources (EY).</summary>
    public const string SourcesManage = "Sources.Manage";

    /// <summary>Administer tenants and applications, and act for any tenant (EY).</summary>
    public const string TenantsManage = "Tenants.Manage";

    public static IReadOnlyList<string> All { get; } = [ScreeningsCreate, ScreeningsRead, SourcesSelect, SourcesManage, TenantsManage];

    private static readonly string[] RoleClaimTypes = ["roles", "role", ClaimTypes.Role];

    public static bool Has(ClaimsPrincipal user, string role)
    {
        ArgumentNullException.ThrowIfNull(user);

        // An API key never administers Radar, even if a forged role claim says otherwise (ADR 0013).
        if ((role is SourcesManage or TenantsManage) && ApiKeyClaims.IsApiKey(user))
        {
            return false;
        }

        return user.Claims.Any(claim => RoleClaimTypes.Contains(claim.Type, StringComparer.Ordinal) && string.Equals(claim.Value, role, StringComparison.OrdinalIgnoreCase));
    }

    public static bool HasAny(ClaimsPrincipal user) => All.Any(role => Has(user, role));
}
