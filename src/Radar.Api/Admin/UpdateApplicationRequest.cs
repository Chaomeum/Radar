using System.Text.Json;
using System.Text.Json.Serialization;
using Radar.Contracts;

namespace Radar.Api.Admin;

/// <summary>Changes to an application: a field that is omitted keeps its value, and an empty text clears it.</summary>
public sealed class UpdateApplicationRequest
{
    private string? _entraAppId;
    private string? _webhookUrl;
    private string? _webhookSecretRef;
    private string? _color;

    /// <summary>New name.</summary>
    public string? Name { get; init; }

    /// <summary>New description; empty clears it, omitting the field keeps it.</summary>
    public string? Description { get; init; }

    /// <summary>New Entra ID client id; empty or null removes it, omitting the field keeps it.</summary>
    public string? EntraAppId
    {
        get => _entraAppId;
        init
        {
            _entraAppId = value;
            EntraAppIdSpecified = true;
        }
    }

    /// <summary>New webhook URL; empty or null disables webhooks, omitting the field keeps it.</summary>
    public string? WebhookUrl
    {
        get => _webhookUrl;
        init
        {
            _webhookUrl = value;
            WebhookUrlSpecified = true;
        }
    }

    /// <summary>New name of the webhook secret; empty or null removes it, omitting the field keeps it.</summary>
    public string? WebhookSecretRef
    {
        get => _webhookSecretRef;
        init
        {
            _webhookSecretRef = value;
            WebhookSecretRefSpecified = true;
        }
    }

    /// <summary>
    /// New colour: a key of the curated palette (navy, burgundy, forest, plum, teal or umber); empty or null clears it so the
    /// portal derives one, omitting the field keeps it.
    /// </summary>
    public string? Color
    {
        get => _color;
        init
        {
            _color = value;
            ColorSpecified = true;
        }
    }

    /// <summary>Whether the body carried <c>entraAppId</c>, even as null: absent keeps the value, present replaces it.</summary>
    [JsonIgnore]
    public bool EntraAppIdSpecified { get; private set; }

    /// <summary>Whether the body carried <c>webhookUrl</c>, even as null.</summary>
    [JsonIgnore]
    public bool WebhookUrlSpecified { get; private set; }

    /// <summary>Whether the body carried <c>webhookSecretRef</c>, even as null.</summary>
    [JsonIgnore]
    public bool WebhookSecretRefSpecified { get; private set; }

    /// <summary>Whether the body carried <c>color</c>, even as null.</summary>
    [JsonIgnore]
    public bool ColorSpecified { get; private set; }

    /// <summary>Activates or deactivates the application. When deactivated, Radar rejects its calls.</summary>
    public bool? IsActive { get; init; }
}
