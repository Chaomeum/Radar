namespace Radar.Api.Admin;

/// <summary>The new address of one key of a source.</summary>
public sealed class UpdateSourceEndpointRequest
{
    /// <summary>Absolute http or https address, without credentials, on a host the source already uses or that <c>Radar:Sources:AllowedHosts</c> allows.</summary>
    public string? Url { get; init; }
}
