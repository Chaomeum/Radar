namespace Radar.Api.Tenancy;

/// <summary>
/// Who is calling (the application) and for which tenant, resolved once per request by
/// <see cref="RequestContextFilter"/>. Outside a request (background services) it stays empty.
/// </summary>
public sealed class RequestContext
{
    public Guid? ApplicationId { get; private set; }

    public string? ApplicationCode { get; private set; }

    public Guid? TenantId { get; private set; }

    public string? TenantCode { get; private set; }

    /// <summary>Public id of the API key the caller signed in with; null for Entra and portal callers.</summary>
    public string? ApiKeyId { get; private set; }

    /// <summary>Whether the caller can administer tenants and act for any of them (EY).</summary>
    public bool CanManageTenants { get; private set; }

    /// <summary>Whether the caller is a person of a client company: it acts only for the tenants it is bound to.</summary>
    public bool IsClient { get; private set; }

    /// <summary>Email of the person who calls (lower case); null for an application, which acts as <see cref="ApplicationCode"/>.</summary>
    public string? Actor { get; private set; }

    /// <summary>Who to record for what this request creates: the person, or else the calling application.</summary>
    public string? ActorOrApplication => Actor ?? ApplicationCode;

    public void SetActor(string? email) => Actor = string.IsNullOrWhiteSpace(email) ? null : email.Trim().ToLowerInvariant();

    public Guid RequiredApplicationId => ApplicationId ?? throw new InvalidOperationException("The application of the request was not resolved.");

    public Guid RequiredTenantId => TenantId ?? throw new InvalidOperationException("The tenant of the request was not resolved; mark the endpoint with [TenantScoped].");

    public string RequiredTenantCode => TenantCode ?? throw new InvalidOperationException("The tenant of the request was not resolved; mark the endpoint with [TenantScoped].");

    public void SetApplication(Guid id, string code, bool canManageTenants)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        ApplicationId = id;
        ApplicationCode = code;
        CanManageTenants = canManageTenants;
    }

    /// <summary>Marks the caller as one that signed in with an API key, which sees only the screenings of its own application.</summary>
    /// <param name="keyId">The public id of the key.</param>
    public void SetApiKey(string keyId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(keyId);
        ApiKeyId = keyId;
    }

    /// <summary>Marks the caller as a client user, which cannot manage tenants nor choose a tenant it is not bound to.</summary>
    public void MarkClient() => IsClient = true;

    public void SetTenant(Guid id, string code)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        TenantId = id;
        TenantCode = code;
    }
}
