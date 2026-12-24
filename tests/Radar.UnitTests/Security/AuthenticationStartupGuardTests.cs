using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Radar.Api;
using Radar.Api.Infrastructure.Security;

namespace Radar.UnitTests.Security;

public sealed class AuthenticationStartupGuardTests
{
    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    [InlineData("QA")]
    public void refuses_to_start_without_jwt_outside_development(string environmentName)
    {
        var exception = Assert.Throws<InvalidOperationException>(() => Register(environmentName, jwtEnabled: false));

        Assert.Contains("Jwt", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void registers_the_header_handler_only_in_development_without_jwt()
    {
        var services = Register(Environments.Development, jwtEnabled: false);

        var scheme = services.BuildServiceProvider().GetRequiredService<IOptions<AuthenticationOptions>>().Value
            .Schemes.Single(candidate => candidate.Name == DevelopmentAuthenticationHandler.SchemeName);
        Assert.Equal(typeof(DevelopmentAuthenticationHandler), scheme.HandlerType);
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("QA")]
    public void never_registers_the_header_handler_with_jwt_enabled_outside_development(string environmentName)
    {
        var services = Register(environmentName, jwtEnabled: true);

        var options = services.BuildServiceProvider().GetRequiredService<IOptions<AuthenticationOptions>>().Value;
        Assert.DoesNotContain(options.Schemes, scheme => scheme.Name == DevelopmentAuthenticationHandler.SchemeName);
    }

    private static ServiceCollection Register(string environmentName, bool jwtEnabled)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Jwt:Enabled"] = jwtEnabled ? "true" : "false" })
            .Build();
        var services = new ServiceCollection();
        RadarApiConfiguration.AddAuthentication(services, configuration, new FakeEnvironment(environmentName));
        return services;
    }

    private sealed class FakeEnvironment(string environmentName) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = environmentName;

        public string ApplicationName { get; set; } = "Radar.Api";

        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;

        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } = new Microsoft.Extensions.FileProviders.NullFileProvider();
    }
}
