namespace Radar.Api.Infrastructure.RateLimiting;

/// <summary>Settings of the limit on the screenings each tenant can create (<c>Radar:RateLimiting</c>; ADR 0011, step 4).</summary>
public sealed class RateLimitingOptions
{
    /// <summary>The configuration section.</summary>
    public const string SectionName = "Radar:RateLimiting";

    /// <summary>Whether the endpoints that create screenings are limited per tenant. Off by default.</summary>
    public bool Enabled { get; set; }

    /// <summary>Most screenings a tenant can create in a minute, counted by each API instance.</summary>
    public int CreationsPerMinute { get; set; } = 60;
}
