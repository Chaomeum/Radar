using Radar.Contracts;

namespace Radar.Api.Infrastructure.Persistence;

/// <summary>A channel that calls the API (iHub AI, Integrity+, a client's own app); it acts for the tenants it is linked to.</summary>
public sealed class ClientApplication
{
    public Guid Id { get; set; }

    public required string Code { get; set; }

    public required string Name { get; set; }

    /// <summary>Short description shown in the applications master.</summary>
    public string? Description { get; set; }

    /// <summary>Key of the curated palette (<c>ApplicationColors</c>); null lets the portal derive the colour.</summary>
    public string? Color { get; set; }

    /// <summary>Client id of its Entra ID app registration (the <c>azp</c> or <c>appid</c> claim of its tokens).</summary>
    public string? EntraAppId { get; set; }

    public string? WebhookUrl { get; set; }

    /// <summary>Name of the secret that signs its webhooks, in <c>Radar:Webhooks:Secrets:{ref}</c>; never the secret itself.</summary>
    public string? WebhookSecretRef { get; set; }

    public bool IsActive { get; set; } = true;

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>Changes on every update: the basis of the entity tag and of optimistic concurrency.</summary>
    public byte[] RowVersion { get; set; } = [];
}
