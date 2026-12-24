using System.Text.Json;

namespace Radar.Api.Admin;

/// <summary>A notification of the inbox of a tenant as EY sees it in the cross-client inbox.</summary>
/// <param name="Id">Id of the notification.</param>
/// <param name="TenantId">Tenant the notification belongs to.</param>
/// <param name="TenantCode">Code of the tenant (the X-Radar-Tenant header to act on it).</param>
/// <param name="TenantName">Name of the tenant.</param>
/// <param name="Type">For example <c>monitoring.run.completed</c>.</param>
/// <param name="Data">Body of the notification; its shape depends on the type.</param>
/// <param name="Link">Portal route it points to.</param>
/// <param name="CreatedAt">When it was created.</param>
/// <param name="ReadAt">When the team of the tenant read it; null while unread.</param>
public sealed record AdminNotificationView(
    Guid Id,
    Guid TenantId,
    string TenantCode,
    string TenantName,
    string Type,
    JsonElement Data,
    string? Link,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ReadAt);
