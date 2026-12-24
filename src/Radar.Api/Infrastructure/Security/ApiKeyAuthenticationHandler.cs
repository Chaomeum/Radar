using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.RegularExpressions;
using FvIntegrityAi.Chassis.Errors;
using FvIntegrityAi.Chassis.Errors.AspNetCore;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Radar.Api.Admin;
using Radar.Api.Infrastructure.Persistence;

namespace Radar.Api.Infrastructure.Security;

/// <summary>
/// Signs in an application by the <c>X-Api-Key</c> header (<c>rdr_{keyId}_{secret}</c>, ADR 0013). The key is found by its
/// public id and its SHA-256 compared in constant time. Whatever fails (malformed, unknown, revoked, expired) answers the same
/// 401; the reason only goes to the log and to <see cref="ApiKeyMetrics"/>. A request with an <c>Authorization</c> header too is refused.
/// </summary>
public sealed partial class ApiKeyAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory loggerFactory,
    UrlEncoder encoder,
    RadarDbContext db,
    TimeProvider clock) : AuthenticationHandler<AuthenticationSchemeOptions>(options, loggerFactory, encoder)
{
    /// <summary>The header with the key.</summary>
    public const string HeaderName = "X-Api-Key";

    private static readonly TimeSpan LastUsedRefresh = TimeSpan.FromMinutes(5);
    private readonly ILogger _logger = loggerFactory.CreateLogger<ApiKeyAuthenticationHandler>();

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (Request.Headers.ContainsKey(HeaderName) && Request.Headers.ContainsKey("Authorization"))
        {
            LogBothHeaders(_logger);
            return AuthenticateResult.Fail("Send either a Bearer token or an API key, not both.");
        }

        var match = KeyFormat().Match(Request.Headers[HeaderName].ToString().Trim());
        if (!match.Success)
        {
            ApiKeyMetrics.Failed("malformed");
            LogRejected(_logger, null, "malformed");
            return AuthenticateResult.Fail("The API key is not valid.");
        }

        var keyId = match.Groups["id"].Value;
        var key = await db.ApplicationApiKeys.AsNoTracking().SingleOrDefaultAsync(candidate => candidate.KeyId == keyId, Context.RequestAborted);
        var presented = Encoding.ASCII.GetBytes(ApiKeySecrets.Hash(match.Value));
        if (key is null || !CryptographicOperations.FixedTimeEquals(presented, Encoding.ASCII.GetBytes(key.KeyHash)))
        {
            ApiKeyMetrics.Failed("unknown");
            LogRejected(_logger, keyId, "unknown");
            return AuthenticateResult.Fail("The API key is not valid.");
        }

        var now = clock.GetUtcNow();
        if (key.RevokedAt is not null || key.ExpiresAt <= now)
        {
            var reason = key.RevokedAt is not null ? "revoked" : "expired";
            ApiKeyMetrics.Failed(reason);
            LogRejected(_logger, keyId, reason);
            return AuthenticateResult.Fail("The API key is not valid.");
        }

        var stale = now - LastUsedRefresh;
        await db.ApplicationApiKeys
            .Where(candidate => candidate.Id == key.Id && (candidate.LastUsedAt == null || candidate.LastUsedAt < stale))
            .ExecuteUpdateAsync(set => set.SetProperty(candidate => candidate.LastUsedAt, now), Context.RequestAborted);

        var claims = new List<Claim>
        {
            new("sub", $"api-key:{keyId}"),
            new(ApiKeyClaims.KeyIdClaim, keyId),
            new(ApiKeyClaims.ApplicationIdClaim, key.ApplicationId.ToString()),
        };
        claims.AddRange(key.Roles.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Select(role => new Claim("roles", role)));
        var identity = new ClaimsIdentity(claims, ApiKeyClaims.SchemeName, "sub", "roles");
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), ApiKeyClaims.SchemeName));
    }

    protected override async Task HandleChallengeAsync(AuthenticationProperties properties) =>
        await ProblemResponses.WriteAsync(Context, CommonError.Unauthorized, "The calling application could not be identified.");

    protected override async Task HandleForbiddenAsync(AuthenticationProperties properties) =>
        await ProblemResponses.WriteAsync(Context, CommonError.Forbidden, "The API key does not allow this operation.");

    [GeneratedRegex("^rdr_(?<id>[a-z0-9]{8})_[A-Za-z0-9_-]{43}$", RegexOptions.CultureInvariant)]
    private static partial Regex KeyFormat();

    [LoggerMessage(Level = LogLevel.Warning, Message = "API key rejected ({Reason}); key_id={KeyId}")]
    private static partial void LogRejected(ILogger logger, string? keyId, string reason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Request with both Authorization and X-Api-Key refused")]
    private static partial void LogBothHeaders(ILogger logger);
}
