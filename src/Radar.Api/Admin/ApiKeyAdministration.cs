using System.Data;
using FvIntegrityAi.Chassis.Errors;
using Microsoft.EntityFrameworkCore;
using Radar.Api.Infrastructure.Persistence;
using Radar.Api.Infrastructure.Security;
using Radar.Api.Tenancy;

namespace Radar.Api.Admin;

/// <summary>Issues, lists and revokes the API keys of an application (ADR 0013). The secret leaves only in the answer to issuing.</summary>
public sealed partial class ApiKeyAdministration(RadarDbContext db, RequestContext context, TimeProvider clock, ILogger<ApiKeyAdministration> logger)
{
    public const int MaxActiveKeys = 2;
    public const int DefaultExpiresInDays = 180;
    public const int MaxExpiresInDays = 365;

    private static readonly string[] AllowedRoles = [RadarRoles.ScreeningsCreate, RadarRoles.ScreeningsRead, RadarRoles.SourcesSelect];

    public async Task<ApiKeyIssuedView> IssueAsync(string code, IssueApiKeyRequest? request, CancellationToken cancellationToken)
    {
        if (request is null)
        {
            throw CommonExceptions.InvalidField("body", "Required: provide roles and, optionally, expiresInDays.");
        }

        var roles = Roles(request.Roles);
        var days = request.ExpiresInDays ?? DefaultExpiresInDays;
        if (days is < 1 or > MaxExpiresInDays)
        {
            throw CommonExceptions.InvalidField("expiresInDays", $"Must be between 1 and {MaxExpiresInDays}.");
        }

        var application = await FindApplicationAsync(code, cancellationToken);
        var (keyId, key) = ApiKeySecrets.Generate();
        var now = clock.GetUtcNow();
        var entity = new ApplicationApiKey
        {
            Id = Guid.CreateVersion7(),
            ApplicationId = application.Id,
            KeyId = keyId,
            KeyHash = ApiKeySecrets.Hash(key),
            Roles = string.Join(',', roles),
            CreatedAt = now,
            CreatedBy = Actor(),
            ExpiresAt = now.AddDays(days),
        };

        // Serializable so two concurrent requests cannot both pass the limit.
        db.ChangeTracker.Clear();
        await db.Database.CreateExecutionStrategy().ExecuteAsync(
            async ct =>
            {
                db.ChangeTracker.Clear();
                await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
                var active = await db.ApplicationApiKeys.CountAsync(k => k.ApplicationId == application.Id && k.RevokedAt == null && k.ExpiresAt > now, ct);
                if (active >= MaxActiveKeys)
                {
                    throw new DomainException(RadarErrors.ApiKeyLimitReached, $"An application can have up to {MaxActiveKeys} active API keys; revoke one first.");
                }

                db.ApplicationApiKeys.Add(entity);
                await db.SaveChangesAsync(ct);
                await transaction.CommitAsync(ct);
            },
            cancellationToken);
        LogIssued(keyId, application.Code);
        return new ApiKeyIssuedView(entity.Id, keyId, key, roles, entity.CreatedAt, entity.ExpiresAt);
    }

    public async Task<IReadOnlyList<ApiKeyView>> ListAsync(string code, CancellationToken cancellationToken)
    {
        var application = await FindApplicationAsync(code, cancellationToken);
        var keys = await db.ApplicationApiKeys.AsNoTracking()
            .Where(k => k.ApplicationId == application.Id)
            .OrderByDescending(k => k.CreatedAt)
            .ThenByDescending(k => k.Id)
            .ToListAsync(cancellationToken);
        var now = clock.GetUtcNow();
        return [.. keys.Select(k => new ApiKeyView(
            k.Id,
            k.KeyId,
            k.Roles.Split(','),
            k.RevokedAt is not null ? "Revoked" : k.ExpiresAt <= now ? "Expired" : "Active",
            k.CreatedAt,
            k.CreatedBy,
            k.ExpiresAt,
            k.RevokedAt,
            k.RevokedBy,
            k.LastUsedAt))];
    }

    /// <summary>Revokes a key; revoking one that is already revoked changes nothing.</summary>
    public async Task RevokeAsync(string code, Guid id, CancellationToken cancellationToken)
    {
        var application = await FindApplicationAsync(code, cancellationToken);
        var key = await db.ApplicationApiKeys.SingleOrDefaultAsync(k => k.Id == id && k.ApplicationId == application.Id, cancellationToken)
            ?? throw new DomainException(RadarErrors.ApiKeyNotFound, $"Application '{application.Code}' has no API key '{id}'.");
        if (key.RevokedAt is not null)
        {
            return;
        }

        key.RevokedAt = clock.GetUtcNow();
        key.RevokedBy = Actor();
        await db.SaveChangesAsync(cancellationToken);
        LogRevoked(key.KeyId, application.Code);
    }

    private static List<string> Roles(IReadOnlyList<string>? requested)
    {
        if (requested is null or { Count: 0 })
        {
            throw new DomainException(RadarErrors.ApiKeyRoleNotAllowed, $"Provide at least one role: {string.Join(", ", AllowedRoles)}.");
        }

        var roles = new List<string>();
        foreach (var role in requested)
        {
            var allowed = AllowedRoles.FirstOrDefault(r => string.Equals(r, role?.Trim(), StringComparison.Ordinal))
                ?? throw new DomainException(RadarErrors.ApiKeyRoleNotAllowed, $"Role '{role}' is not allowed on an API key; allowed: {string.Join(", ", AllowedRoles)}.");
            if (!roles.Contains(allowed))
            {
                roles.Add(allowed);
            }
        }

        return roles;
    }

    private string Actor() => context.ActorOrApplication ?? "unknown";

    private async Task<ClientApplication> FindApplicationAsync(string code, CancellationToken cancellationToken)
    {
        var wanted = code?.Trim() ?? string.Empty;
        return await db.Applications.AsNoTracking().SingleOrDefaultAsync(a => a.Code == wanted, cancellationToken)
            ?? throw new DomainException(RadarErrors.ApplicationNotFound, $"Application '{wanted}' does not exist.");
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Issued API key {KeyId} for application {ApplicationCode}")]
    private partial void LogIssued(string keyId, string applicationCode);

    [LoggerMessage(Level = LogLevel.Information, Message = "Revoked API key {KeyId} of application {ApplicationCode}")]
    private partial void LogRevoked(string keyId, string applicationCode);
}
