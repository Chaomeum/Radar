namespace Radar.Api.Infrastructure.Persistence;

/// <summary>Binds a portal user with the <c>Client</c> role to a tenant it may see; it never reaches any other tenant.</summary>
public sealed class PortalUserTenant
{
    public Guid UserId { get; set; }

    public Guid TenantId { get; set; }

    public DateTimeOffset LinkedAt { get; set; }
}
