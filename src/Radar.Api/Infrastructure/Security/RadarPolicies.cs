using System.Security.Claims;

namespace Radar.Api.Infrastructure.Security;

/// <summary>The authorization policies; every endpoint names one.</summary>
public static class RadarPolicies
{
    public const string CreateScreenings = "radar.screenings.create";
    public const string ReadScreenings = "radar.screenings.read";
    public const string SelectSources = "radar.sources.select";
    public const string ManageSources = "radar.sources.manage";
    public const string ManageTenants = "radar.tenants.manage";

    /// <summary>Any role of Radar: to read the catalog and the current tenant.</summary>
    public const string ReadCatalog = "radar.catalog.read";

    public static void AddRadarPolicies(this Microsoft.AspNetCore.Authorization.AuthorizationOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        AddRole(options, CreateScreenings, RadarRoles.ScreeningsCreate);
        AddRole(options, ReadScreenings, RadarRoles.ScreeningsRead);
        AddRole(options, SelectSources, RadarRoles.SourcesSelect);
        AddRole(options, ManageSources, RadarRoles.SourcesManage);
        AddRole(options, ManageTenants, RadarRoles.TenantsManage);
        options.AddPolicy(ReadCatalog, policy => policy.RequireAuthenticatedUser().RequireAssertion(context => RadarRoles.HasAny(context.User)));
    }

    private static void AddRole(Microsoft.AspNetCore.Authorization.AuthorizationOptions options, string policy, string role) =>
        options.AddPolicy(policy, builder => builder.RequireAuthenticatedUser().RequireAssertion(context => RadarRoles.Has(context.User, role)));
}
