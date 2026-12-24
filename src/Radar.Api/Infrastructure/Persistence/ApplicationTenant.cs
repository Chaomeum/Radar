using Radar.Contracts;

namespace Radar.Api.Infrastructure.Persistence;

/// <summary>Authorizes an application to act for a tenant.</summary>
public sealed class ApplicationTenant
{
    public Guid ApplicationId { get; set; }

    public Guid TenantId { get; set; }

    public DateTimeOffset LinkedAt { get; set; }
}
