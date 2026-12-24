using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Radar.Api.Email;
using Radar.Api.Monitoring;
using Radar.IntegrationTests.Infrastructure;
using Radar.IntegrationTests.Monitoring;

namespace Radar.IntegrationTests.Email;

/// <summary>The email channel end to end with the file provider: staging when a run completes, delivery and the validation of the recipients.</summary>
[Collection(RadarCollection.Name)]
public sealed class EmailChannelTests(RadarFixture fixture)
{
    [Fact]
    public async Task a_completed_run_emails_the_configured_recipients_once()
    {
        var drop = Path.Combine(AppContext.BaseDirectory, "emails-" + Guid.NewGuid().ToString("N"));
        await using var factory = fixture.Factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Radar:Email:Enabled", "true");
            builder.UseSetting("Radar:Email:Provider", "File");
            builder.UseSetting("Radar:Email:FromAddress", "radar@example.test");
            builder.UseSetting("Radar:Email:DropDirectory", drop);
            builder.UseSetting("Radar:Email:PollIntervalSeconds", "3600");
        });
        using var client = factory.CreateClient();
        var a = await fixture.SeedTenantAsync("mail-run");
        await MonitoringTestData.CreateSuppliersAsync(client, a.Application, a.Tenant, 2);
        using var put = await client.SendAsync(SupplierRequests.Json(HttpMethod.Put, a.Application, a.Tenant, "/api/v1/monitoring/settings", new
        {
            enabled = true,
            frequency = "Daily",
            timeOfDay = "03:00",
            timeZone = "UTC",
            notifyOnlyOnChanges = false,
            notifyEmails = new[] { "Ana@Cliente.test", "luis@cliente.test", "ana@cliente.test" },
        }));
        Assert.Equal(HttpStatusCode.OK, put.StatusCode);
        var saved = await put.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(2, saved.GetProperty("notifyEmails").GetArrayLength());
        Assert.True(saved.GetProperty("emailEnabled").GetBoolean());
        var tenantId = await MonitoringTestData.TenantIdAsync(fixture, a.Tenant);
        var scheduler = new MonitoringScheduler(factory.Services.GetRequiredService<IServiceScopeFactory>(), Options.Create(new MonitoringOptions()), new MonitoringLaunchSignal(), TimeProvider.System, NullLogger<MonitoringScheduler>.Instance);

        using var run = await client.SendAsync(SupplierRequests.Json(HttpMethod.Post, a.Application, a.Tenant, "/api/v1/monitoring/runs", new { }));
        Assert.Equal(HttpStatusCode.Accepted, run.StatusCode);
        await MonitoringTestData.CompletePendingAsync(fixture, tenantId, _ => ["Listed"]);
        await scheduler.RunOnceAsync(CancellationToken.None);
        await scheduler.RunOnceAsync(CancellationToken.None);

        Assert.Equal(2, await fixture.ScalarAsync<int>("SELECT COUNT(*) FROM radar.email_deliveries WHERE tenant_id = @t", ("@t", tenantId)));
        var runId = (await run.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetString();
        var staged = await fixture.ScalarAsync<string>("SELECT TOP 1 text_body FROM radar.email_deliveries WHERE tenant_id = @t", ("@t", tenantId));
        Assert.Contains($"http://localhost:4300/monitoreo?corrida={runId}&cliente={Uri.EscapeDataString(a.Tenant)}", staged, StringComparison.Ordinal);
        Assert.DoesNotContain("/monitoring/runs/", staged, StringComparison.Ordinal);
        var dispatcher = new EmailDispatcher(factory.Services.GetRequiredService<IServiceScopeFactory>(), factory.Services.GetRequiredService<IOptions<EmailOptions>>(), TimeProvider.System, NullLogger<EmailDispatcher>.Instance);
        await dispatcher.DispatchBatchAsync(CancellationToken.None);
        await dispatcher.DispatchBatchAsync(CancellationToken.None);

        Assert.Equal(2, await fixture.ScalarAsync<int>("SELECT COUNT(*) FROM radar.email_deliveries WHERE tenant_id = @t AND status = N'Sent'", ("@t", tenantId)));
        using var runsAfter = await client.SendAsync(Screenings.Get(a.Application, a.Tenant, "/api/v1/monitoring/runs"));
        var latest = (await runsAfter.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("content")[0];
        Assert.Equal(2, latest.GetProperty("emailsTotal").GetInt32());
        Assert.Equal(2, latest.GetProperty("emailsSent").GetInt32());
        Assert.Equal(2, Directory.GetFiles(drop, "*.eml").Length);

        using var deliveries = await client.SendAsync(Screenings.Get(a.Application, a.Tenant, "/api/v1/notifications/deliveries?page=0&size=10"));
        Assert.Equal(HttpStatusCode.OK, deliveries.StatusCode);
        var body = await deliveries.Content.ReadFromJsonAsync<JsonElement>();
        var items = body.GetProperty("content").EnumerateArray().ToList();
        Assert.Equal(2, items.Count);
        Assert.All(items, item =>
        {
            Assert.Equal("Email", item.GetProperty("channel").GetString());
            Assert.Equal("Sent", item.GetProperty("status").GetString());
            Assert.NotEqual(JsonValueKind.Null, item.GetProperty("sentAt").ValueKind);
        });

        var other = await fixture.SeedTenantAsync("mail-run-other");
        using var isolated = await client.SendAsync(Screenings.Get(other.Application, other.Tenant, "/api/v1/notifications/deliveries"));
        Assert.Empty((await isolated.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("content").EnumerateArray());
    }

    [Fact]
    public async Task an_invalid_recipient_is_rejected()
    {
        var a = await fixture.SeedTenantAsync("mail-bad");
        using var client = fixture.Factory.CreateClient();

        using var put = await client.SendAsync(SupplierRequests.Json(HttpMethod.Put, a.Application, a.Tenant, "/api/v1/monitoring/settings", new
        {
            enabled = false,
            frequency = "Daily",
            timeOfDay = "03:00",
            timeZone = "UTC",
            notifyOnlyOnChanges = true,
            notifyEmails = new[] { "not-an-email" },
        }));

        Assert.Equal(HttpStatusCode.BadRequest, put.StatusCode);
    }

    [Fact]
    public async Task the_settings_explain_why_email_is_not_sent_without_revealing_secrets()
    {
        var a = await fixture.SeedTenantAsync("mail-diag");
        using var client = fixture.Factory.CreateClient();

        using var response = await client.SendAsync(Screenings.Get(a.Application, a.Tenant, "/api/v1/monitoring/settings"));
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();

        Assert.False(body.GetProperty("emailEnabled").GetBoolean());
        Assert.Equal("NotEnabled", body.GetProperty("emailStatus").GetString());
        Assert.Contains("Radar__Email__Enabled", body.GetProperty("emailMissingSettings").EnumerateArray().Select(item => item.GetString()));
    }

    [Fact]
    public async Task the_test_email_reports_the_missing_configuration()
    {
        var a = await fixture.SeedTenantAsync("mail-test-off");
        using var client = fixture.Factory.CreateClient();

        using var response = await client.SendAsync(SupplierRequests.Json(HttpMethod.Post, a.Application, a.Tenant, "/api/v1/monitoring/email-test", new { }));
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.False(body.GetProperty("succeeded").GetBoolean());
        Assert.Equal("NotEnabled", body.GetProperty("issue").GetString());
    }

    [Fact]
    public async Task the_test_email_goes_to_the_first_recipient_and_leaves_a_trace()
    {
        var drop = Path.Combine(AppContext.BaseDirectory, "emails-" + Guid.NewGuid().ToString("N"));
        await using var factory = fixture.Factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Radar:Email:Enabled", "true");
            builder.UseSetting("Radar:Email:Provider", "File");
            builder.UseSetting("Radar:Email:FromAddress", "radar@example.test");
            builder.UseSetting("Radar:Email:DropDirectory", drop);
            builder.UseSetting("Radar:Email:PollIntervalSeconds", "3600");
        });
        using var client = factory.CreateClient();
        var a = await fixture.SeedTenantAsync("mail-test-on");

        using var empty = await client.SendAsync(SupplierRequests.Json(HttpMethod.Post, a.Application, a.Tenant, "/api/v1/monitoring/email-test", new { }));
        Assert.Equal("NoRecipients", (await empty.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("issue").GetString());

        using var put = await client.SendAsync(SupplierRequests.Json(HttpMethod.Put, a.Application, a.Tenant, "/api/v1/monitoring/settings", new
        {
            enabled = false,
            frequency = "Daily",
            timeOfDay = "03:00",
            timeZone = "UTC",
            notifyOnlyOnChanges = true,
            notifyEmails = new[] { "ana@cliente.test" },
        }));
        var saved = await put.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("FileProvider", saved.GetProperty("emailStatus").GetString());

        using var sent = await client.SendAsync(SupplierRequests.Json(HttpMethod.Post, a.Application, a.Tenant, "/api/v1/monitoring/email-test", new { }));
        var body = await sent.Content.ReadFromJsonAsync<JsonElement>();

        Assert.True(body.GetProperty("succeeded").GetBoolean());
        Assert.Equal("ana@cliente.test", body.GetProperty("recipient").GetString());
        Assert.Single(Directory.GetFiles(drop, "*.eml"));
        using var deliveries = await client.SendAsync(Screenings.Get(a.Application, a.Tenant, "/api/v1/notifications/deliveries"));
        var item = Assert.Single((await deliveries.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("content").EnumerateArray());
        Assert.Equal("Sent", item.GetProperty("status").GetString());
    }
}
