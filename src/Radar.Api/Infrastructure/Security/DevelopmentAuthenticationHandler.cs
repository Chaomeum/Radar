using System.Security.Claims;
using System.Text.Encodings.Web;
using FvIntegrityAi.Chassis.Errors;
using FvIntegrityAi.Chassis.Errors.AspNetCore;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace Radar.Api.Infrastructure.Security;

/// <summary>
/// Only when <c>Jwt:Enabled</c> is false (local development): every request is signed in as the application of the
/// <c>X-Radar-Application</c> header (by default <c>Radar:Development:DefaultApplication</c>) with the roles of
/// <c>X-Radar-Roles</c> (comma-separated; all of them when absent), so the API can be tried from Swagger without tokens.
/// With <c>X-Radar-User</c> (the email of a portal user) the request is a person instead: it carries no roles of its own and
/// the portal user (Admin, Operator or Client) grants them, exactly as with an Entra token.
/// </summary>
public sealed class DevelopmentAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    IConfiguration configuration) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "RadarDevelopment";
    public const string ApplicationHeader = "X-Radar-Application";
    public const string RolesHeader = "X-Radar-Roles";
    public const string UserHeader = "X-Radar-User";
    public const string ApiKeyHeader = "X-Api-Key";
    public const string ApiKeysSection = "Radar:Development:ApiKeys";
    public const string DefaultApplicationKey = "Radar:Development:DefaultApplication";
    public const string FallbackApplication = "radar-dev-local";

    /// <summary>Claim with the code of the application; only trusted when the identity comes from this scheme.</summary>
    public const string ApplicationClaim = "radar_application";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var application = Request.Headers[ApplicationHeader].ToString().Trim();
        var apiKey = Request.Headers[ApiKeyHeader].ToString().Trim();
        if (apiKey.Length > 0)
        {
            // A development key identifies the application without the consumer having to send X-Radar-Application.
            var owner = configuration.GetSection(ApiKeysSection).GetChildren()
                .FirstOrDefault(entry => string.Equals(entry.Key, apiKey, StringComparison.Ordinal))?.Value;
            if (string.IsNullOrWhiteSpace(owner))
            {
                return Task.FromResult(AuthenticateResult.Fail("The API key is not valid."));
            }

            application = owner.Trim();
        }

        if (application.Length == 0)
        {
            application = configuration[DefaultApplicationKey] is { Length: > 0 } configured ? configured.Trim() : FallbackApplication;
        }

        var persona = Request.Headers[UserHeader].ToString().Trim().ToLowerInvariant();
        if (persona.Length > 0)
        {
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(PersonaIdentity(persona)), SchemeName)));
        }

        var requestedRoles = Request.Headers[RolesHeader].ToString();
        var roles = string.IsNullOrWhiteSpace(requestedRoles)
            ? RadarRoles.All
            : requestedRoles.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

        var claims = new List<Claim>
        {
            new("sub", $"dev:{application}"),
            new(ApplicationClaim, application),
        };
        claims.AddRange(roles.Select(role => new Claim("roles", role)));

        var identity = new ClaimsIdentity(claims, SchemeName, "sub", "roles");
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName)));
    }

    private static ClaimsIdentity PersonaIdentity(string email)
    {
        var objectId = new Guid(System.Security.Cryptography.MD5.HashData(System.Text.Encoding.UTF8.GetBytes($"radar-dev:{email}")));
        return new ClaimsIdentity(
            [new("sub", $"dev-user:{email}"), new("oid", objectId.ToString()), new("email", email), new("scp", "access_as_user")],
            SchemeName,
            "sub",
            "roles");
    }

    protected override async Task HandleChallengeAsync(AuthenticationProperties properties) =>
        await ProblemResponses.WriteAsync(Context, CommonError.Unauthorized, "The calling application could not be identified.");

    protected override async Task HandleForbiddenAsync(AuthenticationProperties properties) =>
        await ProblemResponses.WriteAsync(
            Context,
            CommonError.Forbidden,
            $"The application does not have the role this operation requires. In development, check the header {RolesHeader}.");
}
