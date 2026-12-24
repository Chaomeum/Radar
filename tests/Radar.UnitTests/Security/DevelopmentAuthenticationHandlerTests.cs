using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Radar.Api.Infrastructure.Security;

namespace Radar.UnitTests.Security;

public sealed class DevelopmentAuthenticationHandlerTests
{
    [Fact]
    public async Task signs_in_the_application_of_the_header_with_every_role_when_none_is_requested()
    {
        var user = await AuthenticateAsync(new Dictionary<string, string> { [DevelopmentAuthenticationHandler.ApplicationHeader] = " ihub-ai " });

        Assert.Equal("ihub-ai", user.FindFirstValue(DevelopmentAuthenticationHandler.ApplicationClaim));
        Assert.Equal("dev:ihub-ai", user.FindFirstValue("sub"));
        Assert.Equal(RadarRoles.All, user.FindAll("roles").Select(claim => claim.Value));
    }

    [Fact]
    public async Task uses_the_configured_application_and_only_the_requested_roles()
    {
        var user = await AuthenticateAsync(
            new Dictionary<string, string> { [DevelopmentAuthenticationHandler.RolesHeader] = "screenings.read, Sources.Select" },
            new Dictionary<string, string?> { [DevelopmentAuthenticationHandler.DefaultApplicationKey] = " integrity-plus " });

        Assert.Equal("integrity-plus", user.FindFirstValue(DevelopmentAuthenticationHandler.ApplicationClaim));
        Assert.True(RadarRoles.Has(user, RadarRoles.ScreeningsRead));
        Assert.True(RadarRoles.Has(user, RadarRoles.SourcesSelect));
        Assert.False(RadarRoles.Has(user, RadarRoles.ScreeningsCreate));
        Assert.False(RadarRoles.Has(user, RadarRoles.TenantsManage));
    }

    [Fact]
    public async Task without_header_or_configuration_it_is_the_local_application()
    {
        var user = await AuthenticateAsync([]);

        Assert.Equal(DevelopmentAuthenticationHandler.FallbackApplication, user.FindFirstValue(DevelopmentAuthenticationHandler.ApplicationClaim));
    }

    [Fact]
    public async Task an_api_key_identifies_its_application_and_an_unknown_one_is_rejected()
    {
        var settings = new Dictionary<string, string?> { [$"{DevelopmentAuthenticationHandler.ApiKeysSection}:local-key"] = "ihub-ai" };

        var user = await AuthenticateAsync(new Dictionary<string, string> { [DevelopmentAuthenticationHandler.ApiKeyHeader] = "local-key" }, settings);
        Assert.Equal("ihub-ai", user.FindFirstValue(DevelopmentAuthenticationHandler.ApplicationClaim));

        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var handler = new DevelopmentAuthenticationHandler(new StaticOptionsMonitor(), NullLoggerFactory.Instance, UrlEncoder.Default, configuration);
        var context = new DefaultHttpContext();
        context.Request.Headers[DevelopmentAuthenticationHandler.ApiKeyHeader] = "other";
        await handler.InitializeAsync(new AuthenticationScheme(DevelopmentAuthenticationHandler.SchemeName, null, typeof(DevelopmentAuthenticationHandler)), context);

        Assert.False((await handler.AuthenticateAsync()).Succeeded);
    }

    [Fact]
    public void roles_are_read_from_any_role_claim_ignoring_case()
    {
        var entra = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role, "TENANTS.MANAGE")], "Bearer"));
        var other = new ClaimsPrincipal(new ClaimsIdentity([new Claim("scp", RadarRoles.TenantsManage)], "Bearer"));

        Assert.True(RadarRoles.Has(entra, RadarRoles.TenantsManage));
        Assert.True(RadarRoles.HasAny(entra));
        Assert.False(RadarRoles.HasAny(other));
    }

    private static async Task<ClaimsPrincipal> AuthenticateAsync(Dictionary<string, string> headers, Dictionary<string, string?>? settings = null)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings ?? []).Build();
        var handler = new DevelopmentAuthenticationHandler(new StaticOptionsMonitor(), NullLoggerFactory.Instance, UrlEncoder.Default, configuration);
        var context = new DefaultHttpContext();
        foreach (var (name, value) in headers)
        {
            context.Request.Headers[name] = value;
        }

        await handler.InitializeAsync(new AuthenticationScheme(DevelopmentAuthenticationHandler.SchemeName, null, typeof(DevelopmentAuthenticationHandler)), context);
        var result = await handler.AuthenticateAsync();

        Assert.True(result.Succeeded);
        return result.Principal!;
    }

    private sealed class StaticOptionsMonitor : IOptionsMonitor<AuthenticationSchemeOptions>
    {
        public AuthenticationSchemeOptions CurrentValue { get; } = new();

        public AuthenticationSchemeOptions Get(string? name) => CurrentValue;

        public IDisposable? OnChange(Action<AuthenticationSchemeOptions, string?> listener) => null;
    }
}
