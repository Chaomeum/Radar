using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Radar.Api;
using Radar.Api.Infrastructure.Security;

namespace Radar.UnitTests.Security;

public sealed class UnauthenticatedRequestsTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task a_non_development_api_answers_401_without_token_even_with_forged_headers(bool forgedHeaders)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = Environments.Production });
        builder.WebHost.UseTestServer();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Jwt:Enabled"] = "true",
            ["Jwt:Authority"] = "https://login.invalid/tenant/v2.0",
            ["Jwt:Audience"] = "api://radar-tests",
            ["ConnectionStrings:Radar"] = "Server=invalid;Database=radar",
            ["Messaging:Broker"] = "Kafka",
            ["Kafka:BootstrapServers"] = "localhost:1",
        });
        builder.AddRadarApi();
        builder.Services.AddControllers().AddApplicationPart(typeof(RadarApiConfiguration).Assembly);
        builder.Services.RemoveAll<IHostedService>();

        await using var app = builder.Build();
        app.UseRadarApi();
        await app.StartAsync();

        using var client = app.GetTestClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/screenings");
        if (forgedHeaders)
        {
            request.Headers.Add(DevelopmentAuthenticationHandler.ApplicationHeader, "any-application");
            request.Headers.Add(DevelopmentAuthenticationHandler.RolesHeader, "screenings.read");
            request.Headers.Add(DevelopmentAuthenticationHandler.ApiKeyHeader, "forged");
        }

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
