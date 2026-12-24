using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Radar.IntegrationTests.Infrastructure;

namespace Radar.IntegrationTests.Notifications;

/// <summary>The cross-client inbox of EY: every tenant's notifications and unread counts, only for administrators.</summary>
[Collection(RadarCollection.Name)]
public sealed class AdminNotificationsTests(RadarFixture fixture)
{
    [Fact]
    public async Task an_admin_lists_the_notifications_of_every_active_tenant_newest_first_with_its_name()
    {
        var a = await fixture.SeedTenantAsync("inbox-a");
        var b = await fixture.SeedTenantAsync("inbox-b");
        var off = await fixture.SeedTenantAsync("inbox-off");
        await RenameAsync(a.Tenant, "Cliente Inbox A");
        await RenameAsync(b.Tenant, "Cliente Inbox B");
        var older = await SeedNotificationAsync(a.Tenant, "2100-01-01T09:00:00Z", read: false);
        var newer = await SeedNotificationAsync(a.Tenant, "2100-01-01T10:00:00Z", read: false);
        var newest = await SeedNotificationAsync(b.Tenant, "2100-01-01T11:00:00Z", read: true);
        await SeedNotificationAsync(off.Tenant, "2100-01-01T12:00:00Z", read: false);
        await fixture.ScalarAsync<int>("UPDATE radar.tenants SET is_active = 0 WHERE code = @code; SELECT 1;", ("@code", off.Tenant));
        using var http = fixture.Factory.CreateClient();

        using var response = await http.SendAsync(Admin(HttpMethod.Get, "/api/v1/admin/notifications?page=0&size=3"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var items = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("content").EnumerateArray().ToList();
        Assert.Equal([newest, newer, older], items.Select(item => item.GetProperty("id").GetGuid()));
        Assert.Equal("Cliente Inbox B", items[0].GetProperty("tenantName").GetString());
        Assert.Equal(b.Tenant, items[0].GetProperty("tenantCode").GetString());
        Assert.Equal(await TenantIdAsync(b.Tenant), items[0].GetProperty("tenantId").GetGuid());
        Assert.Equal("Cliente Inbox A", items[1].GetProperty("tenantName").GetString());
        Assert.Equal("monitoring.run.completed", items[1].GetProperty("type").GetString());
        Assert.Equal(3, items[1].GetProperty("data").GetProperty("suppliersChanged").GetInt32());
        Assert.Equal(JsonValueKind.Null, items[1].GetProperty("readAt").ValueKind);
    }

    [Fact]
    public async Task the_list_filters_by_tenant_and_by_unread()
    {
        var a = await fixture.SeedTenantAsync("inbox-filter-a");
        var b = await fixture.SeedTenantAsync("inbox-filter-b");
        var unread = await SeedNotificationAsync(a.Tenant, "2026-02-01T10:00:00Z", read: false);
        await SeedNotificationAsync(a.Tenant, "2026-02-01T11:00:00Z", read: true);
        await SeedNotificationAsync(b.Tenant, "2026-02-01T12:00:00Z", read: false);
        var tenantId = await TenantIdAsync(a.Tenant);
        using var http = fixture.Factory.CreateClient();

        using var all = await http.SendAsync(Admin(HttpMethod.Get, $"/api/v1/admin/notifications?tenantId={tenantId}"));
        using var onlyUnread = await http.SendAsync(Admin(HttpMethod.Get, $"/api/v1/admin/notifications?tenantId={tenantId}&unread=true"));

        Assert.Equal(2, (await all.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("content").GetArrayLength());
        var unreadItems = (await onlyUnread.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("content").EnumerateArray().ToList();
        Assert.Equal([unread], unreadItems.Select(item => item.GetProperty("id").GetGuid()));
    }

    [Fact]
    public async Task the_unread_counts_are_grouped_per_tenant_and_leave_out_the_tenants_without_unread()
    {
        var a = await fixture.SeedTenantAsync("inbox-count-a");
        var b = await fixture.SeedTenantAsync("inbox-count-b");
        await RenameAsync(a.Tenant, "Cliente Count A");
        await SeedNotificationAsync(a.Tenant, "2026-02-02T10:00:00Z", read: false);
        await SeedNotificationAsync(a.Tenant, "2026-02-02T11:00:00Z", read: false);
        await SeedNotificationAsync(a.Tenant, "2026-02-02T12:00:00Z", read: true);
        await SeedNotificationAsync(b.Tenant, "2026-02-02T10:00:00Z", read: true);
        using var http = fixture.Factory.CreateClient();

        using var response = await http.SendAsync(Admin(HttpMethod.Get, "/api/v1/admin/notifications/unread-counts"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var counts = (await response.Content.ReadFromJsonAsync<JsonElement>()).EnumerateArray().ToList();
        var countA = Assert.Single(counts, count => count.GetProperty("tenantCode").GetString() == a.Tenant);
        Assert.Equal(2, countA.GetProperty("count").GetInt32());
        Assert.Equal("Cliente Count A", countA.GetProperty("tenantName").GetString());
        Assert.Equal(await TenantIdAsync(a.Tenant), countA.GetProperty("tenantId").GetGuid());
        Assert.DoesNotContain(counts, count => count.GetProperty("tenantCode").GetString() == b.Tenant);
    }

    [Fact]
    public async Task only_the_administrators_of_ey_reach_the_cross_client_inbox()
    {
        var a = await fixture.SeedTenantAsync("inbox-forbidden");
        var operatorEmail = await SeedUserAsync("Operator", "inbox-forbidden");
        var clientEmail = await SeedUserAsync("Client", "inbox-forbidden", a.Tenant);
        using var http = fixture.Factory.CreateClient();

        foreach (var path in new[] { "/api/v1/admin/notifications", "/api/v1/admin/notifications/unread-counts" })
        {
            using var application = new HttpRequestMessage(HttpMethod.Get, path);
            application.Headers.Add("X-Radar-Application", a.Application);
            application.Headers.Add("X-Radar-Roles", "Screenings.Create,Screenings.Read");
            using var asApplication = await http.SendAsync(application);
            using var asOperator = await http.SendAsync(Person(operatorEmail, HttpMethod.Get, path, null, null));
            using var asClient = await http.SendAsync(Person(clientEmail, HttpMethod.Get, path, a.Tenant, null));

            Assert.Equal(HttpStatusCode.Forbidden, asApplication.StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, asOperator.StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, asClient.StatusCode);
        }
    }

    [Fact]
    public async Task an_admin_marks_read_the_notification_of_any_tenant_through_the_tenant_endpoint()
    {
        var a = await fixture.SeedTenantAsync("inbox-read-a");
        var b = await fixture.SeedTenantAsync("inbox-read-b");
        var admin = await SeedUserAsync("Admin", "inbox-read");
        var notification = await SeedNotificationAsync(b.Tenant, "2026-02-03T10:00:00Z", read: false);
        using var http = fixture.Factory.CreateClient();

        // The application of the portal context (a) is not linked to b: an EY administrator still acts for b.
        using var read = await http.SendAsync(Person(admin, HttpMethod.Post, $"/api/v1/notifications/{notification}/read", b.Tenant, a.Application));

        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        Assert.NotEqual(JsonValueKind.Null, (await read.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("readAt").ValueKind);
        using var counts = await http.SendAsync(Admin(HttpMethod.Get, "/api/v1/admin/notifications/unread-counts"));
        var tenants = (await counts.Content.ReadFromJsonAsync<JsonElement>()).EnumerateArray().Select(count => count.GetProperty("tenantCode").GetString());
        Assert.DoesNotContain(b.Tenant, tenants);
    }

    [Fact]
    public async Task archived_notifications_are_left_out_of_the_cross_client_inbox_and_its_unread_counts()
    {
        var a = await fixture.SeedTenantAsync("inbox-archived");
        var inbox = await SeedNotificationAsync(a.Tenant, "2026-02-04T10:00:00Z", read: false);
        var archived = await SeedNotificationAsync(a.Tenant, "2026-02-04T11:00:00Z", read: false);
        await fixture.ScalarAsync<int>("UPDATE radar.notifications SET archived_at = SYSDATETIMEOFFSET() WHERE id = @id; SELECT 1;", ("@id", archived));
        var tenantId = await TenantIdAsync(a.Tenant);
        using var http = fixture.Factory.CreateClient();

        using var list = await http.SendAsync(Admin(HttpMethod.Get, $"/api/v1/admin/notifications?tenantId={tenantId}"));
        using var unread = await http.SendAsync(Admin(HttpMethod.Get, $"/api/v1/admin/notifications?tenantId={tenantId}&unread=true"));
        using var counts = await http.SendAsync(Admin(HttpMethod.Get, "/api/v1/admin/notifications/unread-counts"));

        Assert.Equal([inbox], (await list.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("content").EnumerateArray().Select(item => item.GetProperty("id").GetGuid()));
        Assert.Equal([inbox], (await unread.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("content").EnumerateArray().Select(item => item.GetProperty("id").GetGuid()));
        var count = Assert.Single((await counts.Content.ReadFromJsonAsync<JsonElement>()).EnumerateArray(), entry => entry.GetProperty("tenantCode").GetString() == a.Tenant);
        Assert.Equal(1, count.GetProperty("count").GetInt32());
    }

    private static HttpRequestMessage Admin(HttpMethod method, string path)
    {
        var request = new HttpRequestMessage(method, path);
        request.Headers.Add("X-Radar-Roles", "Tenants.Manage");
        return request;
    }

    private static HttpRequestMessage Person(string email, HttpMethod method, string path, string? tenant, string? application)
    {
        var request = new HttpRequestMessage(method, path);
        request.Headers.Add("X-Radar-User", email);
        if (tenant is not null)
        {
            request.Headers.Add("X-Radar-Tenant", tenant);
        }

        if (application is not null)
        {
            request.Headers.Add("X-Radar-Application", application);
        }

        return request;
    }

    private Task<Guid> TenantIdAsync(string code) =>
        fixture.ScalarAsync<Guid>("SELECT id FROM radar.tenants WHERE code = @code", ("@code", code));

    private Task<int> RenameAsync(string code, string name) =>
        fixture.ScalarAsync<int>("UPDATE radar.tenants SET name = @name WHERE code = @code; SELECT 1;", ("@code", code), ("@name", name));

    private async Task<Guid> SeedNotificationAsync(string tenant, string createdAt, bool read)
    {
        var id = Guid.NewGuid();
        var at = DateTimeOffset.Parse(createdAt, System.Globalization.CultureInfo.InvariantCulture);
        await fixture.ScalarAsync<int>(
            """
            INSERT INTO radar.notifications (id, tenant_id, notification_type, payload, created_at, read_at)
            SELECT @id, t.id, 'monitoring.run.completed', '{"suppliersChanged":3}', @at, CASE WHEN @read = 1 THEN @at END
            FROM radar.tenants t WHERE t.code = @tenant;
            SELECT 1;
            """,
            ("@id", id),
            ("@tenant", tenant),
            ("@at", at),
            ("@read", read));
        return id;
    }

    private async Task<string> SeedUserAsync(string role, string suffix, params string[] tenants)
    {
        var email = $"{role.ToLowerInvariant()}.{suffix}@example.com";
        await fixture.ScalarAsync<int>(
            """
            DECLARE @id UNIQUEIDENTIFIER = NEWID();
            INSERT INTO radar.users (id, email, display_name, role, is_active, created_at, updated_at)
            VALUES (@id, @email, @email, @role, 1, SYSDATETIMEOFFSET(), SYSDATETIMEOFFSET());
            INSERT INTO radar.portal_user_tenants (user_id, tenant_id, linked_at)
            SELECT @id, t.id, SYSDATETIMEOFFSET() FROM radar.tenants t WHERE t.code IN (SELECT value FROM STRING_SPLIT(@tenants, ','));
            SELECT 1;
            """,
            ("@email", email),
            ("@role", role),
            ("@tenants", string.Join(',', tenants)));
        return email;
    }
}
