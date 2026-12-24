namespace Radar.Api.Infrastructure.RateLimiting;

/// <summary>Marks the endpoints that create screenings, which <see cref="CreationRateLimitFilter"/> limits per tenant.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class CreatesScreeningsAttribute : Attribute;
