using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Radar.IntegrationTests.Infrastructure;

namespace Radar.IntegrationTests.Monitoring;

/// <summary>Archiving notifications: the state is shared by the whole client, like the read state (ADR 0006).</summary>
[Collection(RadarCollection.Name)]
public sealed class NotificationArchiveTests(RadarFixture fixture)
{
    [Fact]
    public async Task archiving_moves_a_notification_out_of_the_inbox_and_marks_it_read()
    {
        var a = await fixture.SeedTenantAsync("ntf-arch");
        using var client = fixture.Factory.CreateClient();
        var tenantId = await MonitoringTestData.TenantIdAsync(fixture, a.Tenant);
        var kept = await InsertAsync(tenantId);
        var archived = await InsertAsync(tenantId);

        using var archive = await client.SendAsync(Post(a, $"/api/v1/notifications/{archived}/archive"));
        Assert.Equal(HttpStatusCode.OK, archive.StatusCode);
        var view = await archive.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(JsonValueKind.String, view.GetProperty("archivedAt").ValueKind);
        Assert.Equal(JsonValueKind.String, view.GetProperty("readAt").ValueKind);

        Assert.Equal([kept], await IdsAsync(client, a, "/api/v1/notifications"));
        Assert.Equal([archived], await IdsAsync(client, a, "/api/v1/notifications?archived=true"));
        Assert.Equal(1, await UnreadAsync(client, a));

        using var again = await client.SendAsync(Post(a, $"/api/v1/notifications/{archived}/archive"));
        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
        Assert.Equal(1, await fixture.ScalarAsync<int>("SELECT COUNT(*) FROM radar.notifications WHERE tenant_id = @t AND archived_at IS NOT NULL", ("@t", tenantId)));
    }

    [Fact]
    public async Task unarchiving_returns_the_notification_to_the_inbox_without_changing_its_read_state()
    {
        var a = await fixture.SeedTenantAsync("ntf-unarch");
        using var client = fixture.Factory.CreateClient();
        var tenantId = await MonitoringTestData.TenantIdAsync(fixture, a.Tenant);
        var id = await InsertAsync(tenantId, archived: true);

        using var unarchive = await client.SendAsync(Post(a, $"/api/v1/notifications/{id}/unarchive"));
        Assert.Equal(HttpStatusCode.OK, unarchive.StatusCode);
        var view = await unarchive.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(JsonValueKind.Null, view.GetProperty("archivedAt").ValueKind);
        Assert.Equal(JsonValueKind.Null, view.GetProperty("readAt").ValueKind);

        Assert.Equal([id], await IdsAsync(client, a, "/api/v1/notifications"));
        Assert.Empty(await IdsAsync(client, a, "/api/v1/notifications?archived=true"));
        Assert.Equal(1, await UnreadAsync(client, a));
    }

    [Fact]
    public async Task unread_count_and_read_all_ignore_archived_notifications()
    {
        var a = await fixture.SeedTenantAsync("ntf-arch-unread");
        using var client = fixture.Factory.CreateClient();
        var tenantId = await MonitoringTestData.TenantIdAsync(fixture, a.Tenant);
        await InsertAsync(tenantId);
        var archived = await InsertAsync(tenantId, archived: true);

        Assert.Equal(1, await UnreadAsync(client, a));
        using var all = await client.SendAsync(Post(a, "/api/v1/notifications/read-all"));
        Assert.Equal(1, (await all.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("updated").GetInt32());
        Assert.Equal(1, await fixture.ScalarAsync<int>("SELECT COUNT(*) FROM radar.notifications WHERE id = @id AND read_at IS NULL", ("@id", archived)));
    }

    [Fact]
    public async Task a_client_cannot_archive_the_notifications_of_another_client()
    {
        var a = await fixture.SeedTenantAsync("ntf-arch-iso-a");
        var b = await fixture.SeedTenantAsync("ntf-arch-iso-b");
        using var client = fixture.Factory.CreateClient();
        var id = await InsertAsync(await MonitoringTestData.TenantIdAsync(fixture, a.Tenant));

        using var archive = await client.SendAsync(Post(b, $"/api/v1/notifications/{id}/archive"));
        using var unarchive = await client.SendAsync(Post(b, $"/api/v1/notifications/{id}/unarchive"));

        Assert.Equal(HttpStatusCode.NotFound, archive.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, unarchive.StatusCode);
        Assert.Equal(0, await fixture.ScalarAsync<int>("SELECT COUNT(*) FROM radar.notifications WHERE id = @id AND archived_at IS NOT NULL", ("@id", id)));
    }

    private async Task<Guid> InsertAsync(Guid tenantId, bool archived = false)
    {
        var id = Guid.NewGuid();
        await MonitoringTestData.ExecuteAsync(
            fixture,
            "INSERT INTO radar.notifications (id, tenant_id, notification_type, payload, link, created_at, archived_at) VALUES (@id, @t, N'monitoring.run.completed', N'{}', NULL, SYSDATETIMEOFFSET(), CASE WHEN @archived = 1 THEN SYSDATETIMEOFFSET() END)",
            ("@id", id),
            ("@t", tenantId),
            ("@archived", archived));
        return id;
    }

    private static HttpRequestMessage Post((string Application, string Tenant) tenant, string path) =>
        SupplierRequests.Json(HttpMethod.Post, tenant.Application, tenant.Tenant, path, new { });

    private static async Task<List<Guid>> IdsAsync(HttpClient client, (string Application, string Tenant) tenant, string path)
    {
        using var response = await client.SendAsync(Screenings.Get(tenant.Application, tenant.Tenant, path));
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("content").EnumerateArray().Select(n => n.GetProperty("id").GetGuid()).ToList();
    }

    private static async Task<int> UnreadAsync(HttpClient client, (string Application, string Tenant) tenant)
    {
        using var response = await client.SendAsync(Screenings.Get(tenant.Application, tenant.Tenant, "/api/v1/notifications/unread-count"));
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("count").GetInt32();
    }
}
