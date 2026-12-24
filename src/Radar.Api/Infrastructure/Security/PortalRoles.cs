namespace Radar.Api.Infrastructure.Security;

/// <summary>The roles of the people who use the portal and the Radar roles each one gets.</summary>
public static class PortalRoles
{
    public const string Admin = "Admin";
    public const string Operator = "Operator";

    /// <summary>A person of a client company: sees only the tenants it is bound to and never administers anything.</summary>
    public const string Client = "Client";

    /// <summary>Claim with the portal role (Admin, Operator or Client) of the user.</summary>
    public const string PortalRoleClaim = "radar_portal_role";

    /// <summary>Claim that marks a token of a person (not of an application) whose user exists and is active.</summary>
    public const string PortalUserClaim = "radar_portal_user";

    public static bool IsValid(string? role) => role is Admin or Operator or Client;

    public static IReadOnlyList<string> RolesFor(string role) => role switch
    {
        Admin => RadarRoles.All,
        Client => [RadarRoles.ScreeningsCreate, RadarRoles.ScreeningsRead],
        _ => [RadarRoles.ScreeningsCreate, RadarRoles.ScreeningsRead, RadarRoles.SourcesSelect],
    };
}
