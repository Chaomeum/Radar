using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Radar.IntegrationTests.Infrastructure;

namespace Radar.IntegrationTests;

/// <summary>The colour of an application and the logo of a client: EY administers them and each caller only reads what it may see.</summary>
[Collection(RadarCollection.Name)]
public sealed class BrandingTests(RadarFixture fixture)
{
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D, 0x49, 0x48, 0x44, 0x52];

    [Fact]
    public async Task the_colour_of_an_application_is_set_kept_validated_cleared_and_listed_in_the_projects()
    {
        var caller = await fixture.SeedTenantAsync("brand-color");
        using var http = fixture.Factory.CreateClient();
        var path = $"/api/v1/admin/applications/{caller.Application}";

        using var set = await http.SendAsync(Admin(caller, HttpMethod.Patch, path, Json("""{"color":"teal"}""")));
        Assert.True(set.StatusCode == HttpStatusCode.OK, await set.Content.ReadAsStringAsync());
        Assert.Equal("teal", (await set.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("color").GetString());

        using var renamed = await http.SendAsync(Admin(caller, HttpMethod.Patch, path, Json("""{"name":"Branded"}""")));
        Assert.Equal("teal", (await renamed.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("color").GetString());

        using var projects = await http.SendAsync(Admin(caller, HttpMethod.Get, "/api/v1/me/projects", null));
        Assert.Equal("teal", (await ProjectAsync(projects, caller.Application)).GetProperty("color").GetString());

        using var invalid = await http.SendAsync(Admin(caller, HttpMethod.Patch, path, Json("""{"color":"#ff0000"}""")));
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.Equal("APPLICATION_COLOR_INVALID", (await invalid.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());

        using var cleared = await http.SendAsync(Admin(caller, HttpMethod.Patch, path, Json("""{"color":null}""")));
        Assert.Equal(JsonValueKind.Null, (await cleared.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("color").ValueKind);

        using var read = await http.SendAsync(Admin(caller, HttpMethod.Get, path, null));
        Assert.Equal(JsonValueKind.Null, (await read.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("color").ValueKind);

        using var created = await http.SendAsync(Admin(
            caller, HttpMethod.Post, "/api/v1/admin/applications", Json("""{"code":"brand-color-new","name":"Branded new","color":"Plum"}""")));
        Assert.True(created.StatusCode == HttpStatusCode.Created, await created.Content.ReadAsStringAsync());
        Assert.Equal("plum", (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("color").GetString());

        using var rejected = await http.SendAsync(Admin(
            caller, HttpMethod.Post, "/api/v1/admin/applications", Json("""{"code":"brand-color-bad","name":"Branded bad","color":"red"}""")));
        Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        Assert.Equal("APPLICATION_COLOR_INVALID", (await rejected.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
    }

    [Fact]
    public async Task an_uploaded_logo_is_versioned_served_with_its_etag_revalidated_and_deleted()
    {
        var caller = await fixture.SeedTenantAsync("brand-logo");
        using var http = fixture.Factory.CreateClient();
        var logoPath = $"/api/v1/admin/tenants/{caller.Tenant}/logo";
        var readPath = $"/api/v1/me/tenants/{caller.Tenant}/logo";

        using var uploaded = await http.SendAsync(Admin(caller, HttpMethod.Put, logoPath, Logo(Png, "image/png")));
        Assert.True(uploaded.StatusCode == HttpStatusCode.OK, await uploaded.Content.ReadAsStringAsync());
        var version = (await uploaded.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("logoVersion").GetString();
        Assert.False(string.IsNullOrEmpty(version));

        using var tenant = await http.SendAsync(Admin(caller, HttpMethod.Get, $"/api/v1/admin/tenants/{caller.Tenant}", null));
        Assert.Equal(version, (await tenant.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("logoVersion").GetString());
        using var projects = await http.SendAsync(Admin(caller, HttpMethod.Get, "/api/v1/me/projects", null));
        var listed = (await ProjectAsync(projects, caller.Application)).GetProperty("tenants").EnumerateArray().Single();
        Assert.Equal(version, listed.GetProperty("logoVersion").GetString());

        using var logo = await http.SendAsync(Admin(caller, HttpMethod.Get, readPath, null));
        Assert.Equal(HttpStatusCode.OK, logo.StatusCode);
        Assert.Equal("image/png", logo.Content.Headers.ContentType?.MediaType);
        Assert.Equal(Png, await logo.Content.ReadAsByteArrayAsync());
        Assert.Equal($"\"{version}\"", logo.Headers.ETag?.Tag);
        Assert.True(logo.Headers.CacheControl?.Private);
        Assert.Equal("nosniff", logo.Headers.GetValues("X-Content-Type-Options").Single());

        using var revalidate = Admin(caller, HttpMethod.Get, readPath, null);
        revalidate.Headers.IfNoneMatch.Add(new EntityTagHeaderValue($"\"{version}\""));
        using var notModified = await http.SendAsync(revalidate);
        Assert.Equal(HttpStatusCode.NotModified, notModified.StatusCode);

        using var deleted = await http.SendAsync(Admin(caller, HttpMethod.Delete, logoPath, null));
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        using var gone = await http.SendAsync(Admin(caller, HttpMethod.Get, readPath, null));
        Assert.Equal(HttpStatusCode.NotFound, gone.StatusCode);
        Assert.Equal("TENANT_LOGO_NOT_FOUND", (await gone.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
        using var after = await http.SendAsync(Admin(caller, HttpMethod.Get, $"/api/v1/admin/tenants/{caller.Tenant}", null));
        Assert.Equal(JsonValueKind.Null, (await after.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("logoVersion").ValueKind);
    }

    [Fact]
    public async Task a_logo_that_is_not_an_accepted_image_or_too_large_is_rejected_with_its_code()
    {
        var caller = await fixture.SeedTenantAsync("brand-bad");
        using var http = fixture.Factory.CreateClient();
        var logoPath = $"/api/v1/admin/tenants/{caller.Tenant}/logo";
        var svg = Encoding.UTF8.GetBytes("<svg xmlns=\"http://www.w3.org/2000/svg\"><script>alert(1)</script></svg>");
        var large = new byte[(256 * 1024) + 1];
        Png.CopyTo(large, 0);

        using var disguised = await http.SendAsync(Admin(caller, HttpMethod.Put, logoPath, Logo(svg, "image/png")));
        using var tooLarge = await http.SendAsync(Admin(caller, HttpMethod.Put, logoPath, Logo(large, "image/png")));
        using var unknownTenant = await http.SendAsync(Admin(caller, HttpMethod.Put, "/api/v1/admin/tenants/no-such-tenant/logo", Logo(Png, "image/png")));

        Assert.Equal(HttpStatusCode.UnsupportedMediaType, disguised.StatusCode);
        Assert.Equal("TENANT_LOGO_UNSUPPORTED", (await disguised.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, tooLarge.StatusCode);
        Assert.Equal("TENANT_LOGO_TOO_LARGE", (await tooLarge.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.NotFound, unknownTenant.StatusCode);
        Assert.Equal(0, await fixture.ScalarAsync<int>("SELECT COUNT(*) FROM radar.tenant_logos WHERE tenant_code = @code", ("@code", caller.Tenant)));
    }

    [Fact]
    public async Task a_client_user_reads_the_logos_of_its_own_tenants_only_and_cannot_change_them()
    {
        var own = await fixture.SeedTenantAsync("brand-cli-a");
        var other = await fixture.SeedTenantAsync("brand-cli-b");
        var email = await SeedClientAsync("brand-cli", own.Tenant);
        using var http = fixture.Factory.CreateClient();
        foreach (var tenant in new[] { own, other })
        {
            using var uploaded = await http.SendAsync(Admin(tenant, HttpMethod.Put, $"/api/v1/admin/tenants/{tenant.Tenant}/logo", Logo(Png, "image/png")));
            Assert.Equal(HttpStatusCode.OK, uploaded.StatusCode);
        }

        // The portal asks without X-Radar-Tenant, or acting for a different tenant than the logo's.
        using var ownLogo = await http.SendAsync(AsUser(email, HttpMethod.Get, $"/api/v1/me/tenants/{own.Tenant}/logo"));
        using var otherLogo = await http.SendAsync(AsUser(email, HttpMethod.Get, $"/api/v1/me/tenants/{other.Tenant}/logo"));
        using var change = AsUser(email, HttpMethod.Put, $"/api/v1/admin/tenants/{own.Tenant}/logo");
        change.Content = Logo(Png, "image/png");
        using var changed = await http.SendAsync(change);
        using var projects = await http.SendAsync(AsUser(email, HttpMethod.Get, "/api/v1/me/projects"));

        Assert.Equal(HttpStatusCode.OK, ownLogo.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, otherLogo.StatusCode);
        Assert.Equal("TENANT_NOT_ALLOWED", (await otherLogo.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.Forbidden, changed.StatusCode);
        var listed = (await projects.Content.ReadFromJsonAsync<JsonElement>()).EnumerateArray().SelectMany(project => project.GetProperty("tenants").EnumerateArray()).Single();
        Assert.Equal(own.Tenant, listed.GetProperty("code").GetString());
        Assert.Equal(JsonValueKind.String, listed.GetProperty("logoVersion").ValueKind);
    }

    [Fact]
    public async Task an_application_without_tenants_manage_reads_only_the_logos_of_its_linked_tenants()
    {
        var own = await fixture.SeedTenantAsync("brand-app-a");
        var other = await fixture.SeedTenantAsync("brand-app-b");
        using var http = fixture.Factory.CreateClient();
        foreach (var tenant in new[] { own, other })
        {
            using var uploaded = await http.SendAsync(Admin(tenant, HttpMethod.Put, $"/api/v1/admin/tenants/{tenant.Tenant}/logo", Logo(Png, "image/png")));
            Assert.Equal(HttpStatusCode.OK, uploaded.StatusCode);
        }

        using var ownLogo = await http.SendAsync(AsApplication(own.Application, $"/api/v1/me/tenants/{own.Tenant}/logo"));
        using var otherLogo = await http.SendAsync(AsApplication(own.Application, $"/api/v1/me/tenants/{other.Tenant}/logo"));

        Assert.Equal(HttpStatusCode.OK, ownLogo.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, otherLogo.StatusCode);
    }

    private static HttpRequestMessage Admin((string Application, string Tenant) caller, HttpMethod method, string path, HttpContent? content)
    {
        var request = new HttpRequestMessage(method, path) { Content = content };
        request.Headers.Add("X-Radar-Application", caller.Application);
        request.Headers.Add("X-Radar-Roles", "Tenants.Manage");
        return request;
    }

    private static HttpRequestMessage AsUser(string email, HttpMethod method, string path)
    {
        var request = new HttpRequestMessage(method, path);
        request.Headers.Add("X-Radar-User", email);
        return request;
    }

    private static HttpRequestMessage AsApplication(string application, string path)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Add("X-Radar-Application", application);
        request.Headers.Add("X-Radar-Roles", "Screenings.Read");
        return request;
    }

    private static StringContent Json(string body) => new(body, Encoding.UTF8, "application/json");

    private static MultipartFormDataContent Logo(byte[] bytes, string contentType)
    {
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        return new MultipartFormDataContent { { file, "file", "logo" } };
    }

    private static async Task<JsonElement> ProjectAsync(HttpResponseMessage response, string application)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).EnumerateArray().Single(project => project.GetProperty("code").GetString() == application);
    }

    private async Task<string> SeedClientAsync(string suffix, string tenant)
    {
        var email = $"client.{suffix}@example.com";
        await fixture.ScalarAsync<int>(
            """
            DECLARE @id UNIQUEIDENTIFIER = NEWID();
            INSERT INTO radar.users (id, email, display_name, role, is_active, created_at, updated_at)
            VALUES (@id, @email, @email, 'Client', 1, SYSDATETIMEOFFSET(), SYSDATETIMEOFFSET());
            INSERT INTO radar.portal_user_tenants (user_id, tenant_id, linked_at)
            SELECT @id, t.id, SYSDATETIMEOFFSET() FROM radar.tenants t WHERE t.code = @tenant;
            SELECT 1;
            """,
            ("@email", email),
            ("@tenant", tenant));
        return email;
    }
}
