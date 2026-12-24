using Radar.Api.Infrastructure.Persistence;

namespace Radar.Api.Monitoring;

/// <summary>Something to tell a client, independent of how each channel delivers it.</summary>
/// <param name="TenantId">Tenant that receives it.</param>
/// <param name="TenantCode">Code of that tenant.</param>
/// <param name="ApplicationId">Application of the client that owns the webhook.</param>
/// <param name="Type">The type, one of <see cref="NotificationTypes"/>.</param>
/// <param name="RunId">Monitoring run it comes from.</param>
/// <param name="OccurredAt">When it happened.</param>
/// <param name="Data">Body, <see cref="MonitoringRunCompletedData"/> or <see cref="SupplierFindingsChangedData"/>.</param>
/// <param name="Link">Portal route it points to.</param>
/// <param name="Changes">The changes of the run, for the channels that attach them (email); null for the others.</param>
public sealed record NotificationMessage(Guid TenantId, string TenantCode, Guid ApplicationId, string Type, Guid? RunId, DateTimeOffset OccurredAt, object Data, string? Link, IReadOnlyList<SupplierChange>? Changes = null);
