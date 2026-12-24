using Radar.Contracts;

namespace Radar.Api.Infrastructure.Persistence;

/// <summary>A source the tenant chose to use when it is searched from an application.</summary>
public sealed class TenantSource
{
    public Guid ApplicationId { get; set; }

    public Guid TenantId { get; set; }

    public Guid SourceId { get; set; }

    public DateTimeOffset SelectedAt { get; set; }
}
