namespace Radar.Api.Admin;

/// <summary>How many notifications of one tenant are unread.</summary>
/// <param name="TenantId">Id of the tenant.</param>
/// <param name="TenantCode">Code of the tenant.</param>
/// <param name="TenantName">Name of the tenant.</param>
/// <param name="Count">Unread notifications.</param>
public sealed record TenantUnreadCountView(Guid TenantId, string TenantCode, string TenantName, int Count);
