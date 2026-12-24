using System.Text.Json;
using System.Text.Json.Serialization;
using Radar.Contracts;

namespace Radar.Api.Admin;

/// <summary>An application as EY administers it.</summary>
/// <param name="Id">Application id.</param>
/// <param name="Code">Code (the X-Radar-Application header in development).</param>
/// <param name="Name">Name.</param>
/// <param name="EntraAppId">Entra ID client id.</param>
/// <param name="WebhookUrl">Webhook URL.</param>
/// <param name="WebhookSecretRef">Name of the webhook secret.</param>
/// <param name="IsActive">Whether it is active.</param>
/// <param name="Tenants">Tenants it can act for, with the sources each one chose in this application.</param>
/// <param name="CreatedAt">When it was created.</param>
/// <param name="UpdatedAt">When it last changed.</param>
/// <param name="Version">Version of the record: the same value as the <c>ETag</c> header; send it back in <c>If-Match</c> to avoid overwriting another change.</param>
/// <param name="Description">Short description.</param>
/// <param name="Color">Key of the curated palette (navy, burgundy, forest, plum, teal or umber); null when the portal derives it.</param>
public sealed record ApplicationAdminView(
    Guid Id,
    string Code,
    string Name,
    string? EntraAppId,
    string? WebhookUrl,
    string? WebhookSecretRef,
    bool IsActive,
    IReadOnlyList<LinkedTenantView> Tenants,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    string Version,
    string? Description = null,
    string? Color = null);
