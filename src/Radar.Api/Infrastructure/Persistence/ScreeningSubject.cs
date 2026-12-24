using Radar.Api.Domain.Screening;
using Radar.Contracts;

namespace Radar.Api.Infrastructure.Persistence;

/// <summary>A subject of a screening, with its role.</summary>
public sealed class ScreeningSubject
{
    public const string MainRole = "Subject";

    public Guid Id { get; set; }

    public Guid TenantId { get; set; }

    public Guid ScreeningRequestId { get; set; }

    public Guid SubjectId { get; set; }

    public required string Role { get; set; }

    public int Ordinal { get; set; }

    public Subject? Subject { get; set; }
}
