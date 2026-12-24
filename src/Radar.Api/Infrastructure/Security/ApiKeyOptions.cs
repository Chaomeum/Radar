namespace Radar.Api.Infrastructure.Security;

/// <summary>Switch of the API-key authentication of applications (ADR 0013). Off by default: <c>X-Api-Key</c> gets 401.</summary>
public sealed class ApiKeyOptions
{
    /// <summary>The configuration section.</summary>
    public const string SectionName = "Radar:ApiKeys";

    /// <summary>Whether the <c>X-Api-Key</c> scheme is registered.</summary>
    public bool Enabled { get; set; }
}
