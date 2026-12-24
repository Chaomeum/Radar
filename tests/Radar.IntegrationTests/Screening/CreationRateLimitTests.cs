using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Radar.IntegrationTests.Infrastructure;
using Radar.IntegrationTests.Monitoring;

namespace Radar.IntegrationTests.Screening;

/// <summary>
/// With <c>Radar:RateLimiting:Enabled</c> each tenant can create at most <c>CreationsPerMinute</c> screenings a minute; past
/// that the API answers 429 <c>RATE_LIMITED</c> with <c>Retry-After</c>, and other tenants and reads are not affected.
/// </summary>
[Collection(RadarCollection.Name)]
public sealed class CreationRateLimitTests(RadarFixture fixture)
{
    [Fact]
    public async Task the_creation_past_the_limit_of_a_tenant_gets_429_with_retry_after_and_other_tenants_are_not_affected()
    {
        await using var factory = Limited(enabled: true);
        using var client = factory.CreateClient();
        var a = await fixture.SeedTenantAsync("rate-a");
        var b = await fixture.SeedTenantAsync("rate-b");

        for (var i = 0; i < 60; i++)
        {
            using var created = await client.SendAsync(Screenings.Create(a.Application, a.Tenant, "Acme SAC", $"rate-a-{i}"));
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        }

        using var rejected = await client.SendAsync(Screenings.Create(a.Application, a.Tenant, "Acme SAC", "rate-a-60"));
        var problem = await rejected.Content.ReadFromJsonAsync<JsonElement>();

        Assert.Equal(HttpStatusCode.TooManyRequests, rejected.StatusCode);
        Assert.Equal("application/problem+json", rejected.Content.Headers.ContentType?.MediaType);
        Assert.Equal("RATE_LIMITED", problem.GetProperty("code").GetString());
        Assert.Equal(429, problem.GetProperty("status").GetInt32());
        Assert.Equal("/api/v1/screenings", problem.GetProperty("instance").GetString());
        var retryAfter = rejected.Headers.RetryAfter?.Delta;
        Assert.NotNull(retryAfter);
        Assert.InRange(retryAfter.Value, TimeSpan.FromSeconds(1), TimeSpan.FromMinutes(1));

        using var read = await client.SendAsync(Screenings.Get(a.Application, a.Tenant, "/api/v1/screenings"));
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);

        using var other = await client.SendAsync(Screenings.Create(b.Application, b.Tenant, "Acme SAC", "rate-b-0"));
        Assert.Equal(HttpStatusCode.Created, other.StatusCode);
    }

    [Fact]
    public async Task without_the_option_creations_are_not_limited()
    {
        await using var factory = Limited(enabled: false, creationsPerMinute: 1);
        using var client = factory.CreateClient();
        var a = await fixture.SeedTenantAsync("rate-off");

        for (var i = 0; i < 3; i++)
        {
            using var created = await client.SendAsync(Screenings.Create(a.Application, a.Tenant, "Acme SAC", $"rate-off-{i}"));
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        }
    }

    [Fact]
    public async Task a_supplier_batch_counts_one_creation_per_supplier()
    {
        await using var factory = Limited(enabled: true, creationsPerMinute: 3);
        using var client = factory.CreateClient();
        var a = await fixture.SeedTenantAsync("rate-batch");
        var suppliers = await MonitoringTestData.CreateSuppliersAsync(client, a.Application, a.Tenant, 2);

        using var batch = await client.SendAsync(SupplierRequests.Json(HttpMethod.Post, a.Application, a.Tenant, "/api/v1/suppliers/screenings", new { supplierIds = suppliers }));
        Assert.Equal(HttpStatusCode.OK, batch.StatusCode);

        using var third = await client.SendAsync(Screenings.Create(a.Application, a.Tenant, "Acme SAC", "rate-batch-3"));
        Assert.Equal(HttpStatusCode.Created, third.StatusCode);

        using var fourth = await client.SendAsync(Screenings.Create(a.Application, a.Tenant, "Acme SAC", "rate-batch-4"));
        Assert.Equal(HttpStatusCode.TooManyRequests, fourth.StatusCode);
    }

    [Fact]
    public async Task a_monitoring_run_started_by_hand_is_limited_too()
    {
        await using var factory = Limited(enabled: true, creationsPerMinute: 1);
        using var client = factory.CreateClient();
        var a = await fixture.SeedTenantAsync("rate-run");

        using var created = await client.SendAsync(Screenings.Create(a.Application, a.Tenant, "Acme SAC", "rate-run-0"));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        using var run = await client.SendAsync(SupplierRequests.Json(HttpMethod.Post, a.Application, a.Tenant, "/api/v1/monitoring/runs", new { }));
        var problem = await run.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(HttpStatusCode.TooManyRequests, run.StatusCode);
        Assert.Equal("RATE_LIMITED", problem.GetProperty("code").GetString());
    }

    private WebApplicationFactory<Program> Limited(bool enabled, int? creationsPerMinute = null) => fixture.Factory.WithWebHostBuilder(builder =>
    {
        builder.UseSetting("Radar:RateLimiting:Enabled", enabled ? "true" : "false");
        if (creationsPerMinute is { } limit)
        {
            builder.UseSetting("Radar:RateLimiting:CreationsPerMinute", limit.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
    });
}
