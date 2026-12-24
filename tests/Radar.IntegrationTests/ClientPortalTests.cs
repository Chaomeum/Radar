using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Radar.IntegrationTests.Infrastructure;

namespace Radar.IntegrationTests;

/// <summary>A person of a client company only reaches its own tenants and nothing administrative; EY staff reaches every tenant.</summary>
[Collection(RadarCollection.Name)]
public sealed class ClientPortalTests(RadarFixture fixture)
{
    [Fact]
    public async Task a_client_user_reads_its_own_tenant_and_cannot_read_another_one()
    {
        var a = await fixture.SeedTenantAsync("cli-a");
        var b = await fixture.SeedTenantAsync("cli-b");
        var email = await SeedUserAsync("Client", "cli-a", a.Tenant);
        using var http = fixture.Factory.CreateClient();
        using var created = await http.SendAsync(Screenings.Create(b.Application, b.Tenant, "Other Tenant Subject SA", "cli-b-1"));
        var foreignId = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        using var own = await http.SendAsync(As(email, "/api/v1/screenings", a.Tenant));
        using var implicitTenant = await http.SendAsync(As(email, "/api/v1/screenings", null));
        using var otherTenant = await http.SendAsync(As(email, "/api/v1/screenings", b.Tenant));
        using var otherApplication = await http.SendAsync(As(email, $"/api/v1/screenings/{foreignId}", b.Tenant, b.Application));

        Assert.Equal(HttpStatusCode.OK, own.StatusCode);
        Assert.Equal(HttpStatusCode.OK, implicitTenant.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, otherTenant.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, otherApplication.StatusCode);
    }

    [Fact]
    public async Task a_client_user_cannot_use_the_admin_endpoints_nor_change_its_sources()
    {
        var a = await fixture.SeedTenantAsync("cli-adm");
        var email = await SeedUserAsync("Client", "cli-adm", a.Tenant);
        using var http = fixture.Factory.CreateClient();

        foreach (var path in new[] { "/api/v1/admin/tenants", "/api/v1/admin/sources", "/api/v1/admin/users", "/api/v1/admin/applications" })
        {
            using var response = await http.SendAsync(As(email, path, a.Tenant));
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }

        using var put = As(email, "/api/v1/tenant/sources", a.Tenant, method: HttpMethod.Put);
        put.Content = JsonContent.Create(new { sources = Array.Empty<string>() });
        using var replaced = await http.SendAsync(put);
        Assert.Equal(HttpStatusCode.Forbidden, replaced.StatusCode);
    }

    [Fact]
    public async Task a_client_user_sees_only_its_assigned_sources_and_its_own_projects()
    {
        var a = await fixture.SeedTenantAsync("cli-src-a");
        await fixture.SeedTenantAsync("cli-src-b");
        var email = await SeedUserAsync("Client", "cli-src", a.Tenant);
        using var http = fixture.Factory.CreateClient();

        using var sources = await http.SendAsync(As(email, "/api/v1/sources", a.Tenant));
        using var projects = await http.SendAsync(As(email, "/api/v1/me/projects", null, application: null));
        using var me = await http.SendAsync(As(email, "/api/v1/me", null, application: null));

        var listed = await sources.Content.ReadFromJsonAsync<JsonElement>();
        Assert.All(listed.EnumerateArray(), source => Assert.True(source.GetProperty("selected").GetBoolean()));
        var tenants = (await projects.Content.ReadFromJsonAsync<JsonElement>()).EnumerateArray()
            .SelectMany(project => project.GetProperty("tenants").EnumerateArray().Select(tenant => tenant.GetProperty("code").GetString()))
            .ToList();
        Assert.Equal([a.Tenant], tenants);
        var profile = await me.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Client", profile.GetProperty("role").GetString());
        Assert.Equal(a.Tenant, profile.GetProperty("tenants")[0].GetString());
    }

    [Fact]
    public async Task an_application_without_tenants_manage_sees_only_its_own_project_in_me_projects()
    {
        var a = await fixture.SeedTenantAsync("proj-a");
        var b = await fixture.SeedTenantAsync("proj-b");
        using var http = fixture.Factory.CreateClient();

        using var own = new HttpRequestMessage(HttpMethod.Get, "/api/v1/me/projects");
        own.Headers.Add("X-Radar-Application", a.Application);
        own.Headers.Add("X-Radar-Roles", "Screenings.Read");
        using var ownResponse = await http.SendAsync(own);
        using var admin = new HttpRequestMessage(HttpMethod.Get, "/api/v1/me/projects");
        admin.Headers.Add("X-Radar-Application", a.Application);
        admin.Headers.Add("X-Radar-Roles", "Tenants.Manage");
        using var adminResponse = await http.SendAsync(admin);

        var projects = (await ownResponse.Content.ReadFromJsonAsync<JsonElement>()).EnumerateArray().ToList();
        var project = Assert.Single(projects);
        Assert.Equal(a.Application, project.GetProperty("code").GetString());
        Assert.Equal([a.Tenant], project.GetProperty("tenants").EnumerateArray().Select(tenant => tenant.GetProperty("code").GetString()));
        var everything = (await adminResponse.Content.ReadFromJsonAsync<JsonElement>()).EnumerateArray().Select(item => item.GetProperty("code").GetString()).ToList();
        Assert.Contains(a.Application, everything);
        Assert.Contains(b.Application, everything);
    }
    [Fact]
    public async Task an_admin_user_reaches_every_tenant_and_the_admin_endpoints()
    {
        var a = await fixture.SeedTenantAsync("adm-a");
        var b = await fixture.SeedTenantAsync("adm-b");
        var email = await SeedUserAsync("Admin", "adm");
        using var http = fixture.Factory.CreateClient();

        using var tenantA = await http.SendAsync(As(email, "/api/v1/screenings", a.Tenant, a.Application));
        using var tenantB = await http.SendAsync(As(email, "/api/v1/screenings", b.Tenant, b.Application));
        using var admin = await http.SendAsync(As(email, "/api/v1/admin/tenants", null, null));

        Assert.Equal(HttpStatusCode.OK, tenantA.StatusCode);
        Assert.Equal(HttpStatusCode.OK, tenantB.StatusCode);
        Assert.Equal(HttpStatusCode.OK, admin.StatusCode);
    }

    [Fact]
    public async Task a_client_user_without_a_tenant_binding_cannot_be_created()
    {
        using var http = fixture.Factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/admin/users")
        {
            Content = JsonContent.Create(new { email = "unbound.client@example.com", displayName = "Unbound", role = "Client" }),
        };
        request.Headers.Add("X-Radar-Application", "radar-dev-local");

        using var response = await http.SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private static HttpRequestMessage As(string email, string path, string? tenant, string? application = null, HttpMethod? method = null)
    {
        var request = new HttpRequestMessage(method ?? HttpMethod.Get, path);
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
