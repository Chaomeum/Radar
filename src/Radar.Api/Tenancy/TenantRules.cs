using FvIntegrityAi.Chassis.Errors;

namespace Radar.Api.Tenancy;

/// <summary>Which tenant a request acts for.</summary>
public static class TenantRules
{
    public const string TenantHeader = "X-Radar-Tenant";

    /// <summary>
    /// With <paramref name="requestedCode"/>: that tenant, if it exists, is active and the application is linked to it
    /// (an application that manages tenants can act for any). Without it: the only active tenant the application is linked to.
    /// </summary>
    /// <param name="requestedCode">The <c>X-Radar-Tenant</c> header, if any.</param>
    /// <param name="canManageTenants">Whether the caller has <c>Tenants.Manage</c>.</param>
    /// <param name="requested">The tenant with <paramref name="requestedCode"/>, or null when there is none.</param>
    /// <param name="linked">The tenants the application is linked to.</param>
    public static TenantRef Choose(string? requestedCode, bool canManageTenants, TenantRef? requested, IReadOnlyCollection<TenantRef> linked)
    {
        ArgumentNullException.ThrowIfNull(linked);
        if (!string.IsNullOrWhiteSpace(requestedCode))
        {
            if (requested is null || !requested.IsActive)
            {
                throw new DomainException(RadarErrors.TenantNotAllowed, $"Tenant '{requestedCode.Trim()}' does not exist or is not active.");
            }

            if (canManageTenants || linked.Any(tenant => tenant.Id == requested.Id))
            {
                return requested;
            }

            throw new DomainException(RadarErrors.TenantNotAllowed, $"The application is not authorized to act for tenant '{requested.Code}'.");
        }

        var active = linked.Where(tenant => tenant.IsActive).ToList();
        return active.Count switch
        {
            1 => active[0],
            0 when canManageTenants => throw new DomainException(RadarErrors.TenantRequired, $"Provide the tenant in the {TenantHeader} header."),
            0 => throw new DomainException(RadarErrors.TenantNotAllowed, "The application is not linked to any active tenant."),
            _ => throw new DomainException(RadarErrors.TenantRequired, $"The application acts for several tenants: say which one in the {TenantHeader} header."),
        };
    }
}
