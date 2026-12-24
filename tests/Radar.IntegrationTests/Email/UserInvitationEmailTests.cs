using System.Net;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Radar.Api.Email;
using Radar.IntegrationTests.Infrastructure;

namespace Radar.IntegrationTests.Email;

/// <summary>The invitation email when an administrator creates a user: staged with the user, switched by <c>Radar:Email:UserNotifications</c>, sent once.</summary>
[Collection(RadarCollection.Name)]
public sealed class UserInvitationEmailTests(RadarFixture fixture)
{
    private static HttpRequestMessage CreateUser((string Application, string Tenant) caller, string email)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/admin/users")
        {
            Content = new StringContent($$"""{"email":"{{email}}","displayName":"Ana <b>Ruiz</b>","role":"Operator"}""", Encoding.UTF8, "application/json"),
        };
        request.Headers.Add("X-Radar-Application", caller.Application);
        request.Headers.Add("X-Radar-Tenant", caller.Tenant);
        request.Headers.Add("X-Radar-Roles", "Tenants.Manage");
        return request;
    }

    private static Action<IWebHostBuilder> WithEmail(string userNotifications, string drop) => builder =>
    {
        builder.UseSetting("Radar:Email:Enabled", "true");
        builder.UseSetting("Radar:Email:Provider", "File");
        builder.UseSetting("Radar:Email:FromAddress", "radar@example.test");
        builder.UseSetting("Radar:Email:DropDirectory", drop);
        builder.UseSetting("Radar:Email:PollIntervalSeconds", "3600");
        builder.UseSetting("Radar:Email:UserNotifications", userNotifications);
    };

    [Fact]
    public async Task creating_a_user_queues_one_invitation_that_the_dispatcher_sends()
    {
        var drop = Path.Combine(AppContext.BaseDirectory, "emails-" + Guid.NewGuid().ToString("N"));
        await using var factory = fixture.Factory.WithWebHostBuilder(WithEmail("true", drop));
        using var client = factory.CreateClient();
        var caller = await fixture.SeedTenantAsync("inv-on");
        var email = $"inv-{Guid.NewGuid():N}@example.test";

        using var created = await client.SendAsync(CreateUser(caller, email));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        Assert.Equal(1, await fixture.ScalarAsync<int>("SELECT COUNT(*) FROM radar.email_deliveries WHERE recipient = @r AND tenant_id IS NULL AND user_id IS NOT NULL AND dedup_key LIKE N'user-invited:%'", ("@r", email)));
        var html = await fixture.ScalarAsync<string>("SELECT html_body FROM radar.email_deliveries WHERE recipient = @r", ("@r", email));
        Assert.DoesNotContain("<b>Ruiz</b>", html, StringComparison.Ordinal);
        var dispatcher = new EmailDispatcher(factory.Services.GetRequiredService<IServiceScopeFactory>(), factory.Services.GetRequiredService<IOptions<EmailOptions>>(), TimeProvider.System, NullLogger<EmailDispatcher>.Instance);
        await dispatcher.DispatchBatchAsync(CancellationToken.None);
        Assert.Equal("Sent", await fixture.ScalarAsync<string>("SELECT status FROM radar.email_deliveries WHERE recipient = @r", ("@r", email)));
    }

    [Fact]
    public async Task no_invitation_is_queued_while_the_switch_is_off()
    {
        var drop = Path.Combine(AppContext.BaseDirectory, "emails-" + Guid.NewGuid().ToString("N"));
        await using var factory = fixture.Factory.WithWebHostBuilder(WithEmail("false", drop));
        using var client = factory.CreateClient();
        var caller = await fixture.SeedTenantAsync("inv-off");
        var email = $"inv-{Guid.NewGuid():N}@example.test";

        using var created = await client.SendAsync(CreateUser(caller, email));

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal(0, await fixture.ScalarAsync<int>("SELECT COUNT(*) FROM radar.email_deliveries WHERE recipient = @r", ("@r", email)));
    }

    [Fact]
    public async Task the_same_dedup_key_cannot_be_queued_twice_even_concurrently()
    {
        var key = $"user-invited:{Guid.NewGuid():N}";
        async Task<bool> InsertAsync()
        {
            await using var connection = new SqlConnection(fixture.ConnectionString);
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = """
                INSERT INTO radar.email_deliveries (id, recipient, subject, text_body, html_body, status, next_attempt_at, created_at, dedup_key)
                VALUES (NEWID(), N'dedup@example.test', N's', N't', N'h', N'Pending', SYSDATETIMEOFFSET(), SYSDATETIMEOFFSET(), @k)
                """;
            command.Parameters.AddWithValue("@k", key);
            try
            {
                await command.ExecuteNonQueryAsync();
                return true;
            }
            catch (SqlException exception) when (exception.Number is 2601 or 2627)
            {
                return false;
            }
        }

        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => InsertAsync()));

        Assert.Equal(1, results.Count(inserted => inserted));
    }
}
