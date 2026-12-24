using FvIntegrityAi.Chassis.Errors;

namespace Radar.Api.Tenancy;

/// <summary>A tenant as the resolution of the request sees it.</summary>
public sealed record TenantRef(Guid Id, string Code, bool IsActive);
