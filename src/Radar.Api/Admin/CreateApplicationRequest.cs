using System.Text.Json;
using System.Text.Json.Serialization;
using Radar.Contracts;

namespace Radar.Api.Admin;

/// <summary>A new application that calls Radar.</summary>
public sealed class CreateApplicationRequest
{
    /// <summary>Unique application code: lowercase letters, digits and hyphens (for example <c>ihub-ai</c>).</summary>
    public string? Code { get; init; }

    /// <summary>Application name.</summary>
    public string? Name { get; init; }

    /// <summary>Short description of the application.</summary>
    public string? Description { get; init; }

    /// <summary>Client id (GUID) of its Entra ID app registration; it is how Radar recognizes it in the token.</summary>
    public string? EntraAppId { get; init; }

    /// <summary>URL that receives the webhooks (https; http only for localhost).</summary>
    public string? WebhookUrl { get; init; }

    /// <summary>Name of the secret used to sign the webhooks (<c>Radar:Webhooks:Secrets:{name}</c>); never the secret itself.</summary>
    public string? WebhookSecretRef { get; init; }

    /// <summary>Colour: a key of the curated palette (navy, burgundy, forest, plum, teal or umber); empty or null lets the portal derive one.</summary>
    public string? Color { get; init; }
}
