using FvIntegrityAi.Chassis.Errors;

namespace Radar.Api.Tenancy;

/// <summary>Marks the endpoints that act for a tenant; the tenant comes from <c>X-Radar-Tenant</c> or the only link of the application.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, Inherited = true)]
public sealed class TenantScopedAttribute : Attribute;
