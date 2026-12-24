using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Radar.IntegrationTests.Infrastructure;

namespace Radar.IntegrationTests;

/// <summary>Addresses of the sources (ADR 0014): who sees and changes them, what is validated, the default and the history.</summary>
[Collection(RadarCollection.Name)]
public sealed class SourceEndpointsTests(RadarFixture fixture)
{
    private const string Settings = """{"apiUrl":"https://api.example.pe/v1","tokenUrl":"https://api.example.pe/token","password":"s3cret-pw","username":"ind-user","clientId":"cid-42","maxSanctions":20}""";

    [Theory]
    [InlineData("Admin", HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.OK)]
    [InlineData("Operator", HttpStatusCode.OK, HttpStatusCode.Forbidden, HttpStatusCode.Forbidden)]
    [InlineData("Client", HttpStatusCode.Forbidden, HttpStatusCode.Forbidden, HttpStatusCode.Forbidden)]
    public async Task the_role_decides_who_reads_the_addresses_the_history_and_who_changes_them(string role, HttpStatusCode read, HttpStatusCode change, HttpStatusCode adminHistory)
    {
        var (caller, code) = await SeedAsync($"rm-{role}");
        var email = await SeedUserAsync(role, $"rm-{role}", caller.Tenant);
        using var http = fixture.Factory.CreateClient();

        using var endpoints = await http.SendAsync(As(email, caller, HttpMethod.Get, $"/api/v1/sources/{code}/endpoints"));
        using var history = await http.SendAsync(As(email, caller, HttpMethod.Get, $"/api/v1/sources/{code}/endpoints/changes"));
        using var put = await http.SendAsync(As(email, caller, HttpMethod.Put, $"/api/v1/admin/sources/{code}/endpoints/apiUrl", """{"url":"https://api.example.pe/v2"}"""));
        using var delete = await http.SendAsync(As(email, caller, HttpMethod.Delete, $"/api/v1/admin/sources/{code}/endpoints/apiUrl"));
        using var all = await http.SendAsync(As(email, caller, HttpMethod.Get, $"/api/v1/admin/sources/{code}/changes"));

        Assert.Equal(read, endpoints.StatusCode);
        Assert.Equal(read, history.StatusCode);
        Assert.Equal(change, put.StatusCode);
        Assert.Equal(change, delete.StatusCode);
        Assert.Equal(adminHistory, all.StatusCode);
    }

    [Fact]
    public async Task an_api_key_cannot_read_nor_change_the_addresses()
    {
        var (caller, code) = await SeedAsync("rm-key");
        var key = await fixture.SeedApiKeyAsync(caller.Application, roles: "Screenings.Read,Sources.Select,Sources.Manage");
        using var http = fixture.ApiKeysFactory.CreateClient();

        foreach (var (method, path) in new[]
                 {
                     (HttpMethod.Get, $"/api/v1/sources/{code}/endpoints"),
                     (HttpMethod.Get, $"/api/v1/sources/{code}/endpoints/changes"),
                     (HttpMethod.Put, $"/api/v1/admin/sources/{code}/endpoints/apiUrl"),
                     (HttpMethod.Get, $"/api/v1/admin/sources/{code}/changes"),
                 })
        {
            using var request = new HttpRequestMessage(method, path) { Content = new StringContent("""{"url":"https://api.example.pe/v2"}""", Encoding.UTF8, "application/json") };
            request.Headers.Add("X-Api-Key", key);
            request.Headers.Add("X-Radar-Tenant", caller.Tenant);
            using var response = await http.SendAsync(request);
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }
    }

    [Fact]
    public async Task the_addresses_never_include_secrets_identifiers_or_other_settings()
    {
        var (caller, code) = await SeedAsync("list");
        var email = await SeedUserAsync("Operator", "list", caller.Tenant);
        using var http = fixture.Factory.CreateClient();

        using var response = await http.SendAsync(As(email, caller, HttpMethod.Get, $"/api/v1/sources/{code}/endpoints"));
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var keys = JsonDocument.Parse(body).RootElement.EnumerateArray().Select(item => item.GetProperty("key").GetString()).ToList();
        Assert.Equal(["apiUrl", "tokenUrl"], keys);
        Assert.DoesNotContain("s3cret-pw", body, StringComparison.Ordinal);
        Assert.DoesNotContain("ind-user", body, StringComparison.Ordinal);
        Assert.DoesNotContain("cid-42", body, StringComparison.Ordinal);
        Assert.DoesNotContain("maxSanctions", body, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("https://attacker.example/v1")]
    [InlineData("http://169.254.169.254/latest")]
    [InlineData("http://10.0.0.5/x")]
    [InlineData("https://user@api.example.pe/v1")]
    [InlineData("ftp://api.example.pe/v1")]
    [InlineData("")]
    public async Task put_rejects_a_foreign_host_a_private_address_credentials_and_what_is_not_http(string url)
    {
        var (caller, code) = await SeedAsync("bad");
        var email = await SeedUserAsync("Admin", "bad", caller.Tenant);
        using var http = fixture.Factory.CreateClient();

        using var response = await http.SendAsync(As(email, caller, HttpMethod.Put, $"/api/v1/admin/sources/{code}/endpoints/apiUrl", JsonSerializer.Serialize(new { url })));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(0, await fixture.ScalarAsync<int>("SELECT COUNT(*) FROM radar.source_changes WHERE source_code = @code", ("@code", code)));
    }

    [Fact]
    public async Task an_unknown_key_or_one_that_is_not_an_address_is_404_with_a_stable_code()
    {
        var (caller, code) = await SeedAsync("nokey");
        var email = await SeedUserAsync("Admin", "nokey", caller.Tenant);
        using var http = fixture.Factory.CreateClient();

        foreach (var key in new[] { "missingUrl", "password", "maxSanctions" })
        {
            using var response = await http.SendAsync(As(email, caller, HttpMethod.Put, $"/api/v1/admin/sources/{code}/endpoints/{key}", """{"url":"https://api.example.pe/v2"}"""));
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            Assert.Equal("SOURCE_ENDPOINT_NOT_FOUND", (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
        }
    }

    [Fact]
    public async Task put_changes_the_address_and_delete_restores_the_default_and_both_are_recorded()
    {
        var (caller, code) = await SeedAsync("flow");
        var email = await SeedUserAsync("Admin", "flow", caller.Tenant);
        using var http = fixture.Factory.CreateClient();
        var path = $"/api/v1/admin/sources/{code}/endpoints/apiUrl";

        using var changed = await http.SendAsync(As(email, caller, HttpMethod.Put, path, """{"url":"https://api.example.pe/v2?token=abc"}"""));
        var view = await changed.Content.ReadFromJsonAsync<JsonElement>();
        using var listed = await http.SendAsync(As(email, caller, HttpMethod.Get, $"/api/v1/sources/{code}/endpoints"));
        var after = (await listed.Content.ReadFromJsonAsync<JsonElement>()).EnumerateArray().Single(item => item.GetProperty("key").GetString() == "apiUrl");
        using var restored = await http.SendAsync(As(email, caller, HttpMethod.Delete, path));
        var back = await restored.Content.ReadFromJsonAsync<JsonElement>();
        using var history = await http.SendAsync(As(email, caller, HttpMethod.Get, $"/api/v1/sources/{code}/endpoints/changes"));
        var rows = (await history.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("content").EnumerateArray().ToList();

        Assert.Equal(HttpStatusCode.OK, changed.StatusCode);
        Assert.False(view.GetProperty("isDefault").GetBoolean());
        Assert.False(after.GetProperty("isDefault").GetBoolean());
        Assert.Equal(email, after.GetProperty("updatedBy").GetString());
        Assert.Equal(HttpStatusCode.OK, restored.StatusCode);
        Assert.Equal("https://api.example.pe/v1", back.GetProperty("url").GetString());
        Assert.True(back.GetProperty("isDefault").GetBoolean());
        Assert.Equal(2, rows.Count);
        Assert.Equal("https://api.example.pe/v1", rows[0].GetProperty("newValue").GetString());
        Assert.Equal("https://api.example.pe/v2?token=abc", rows[0].GetProperty("oldValue").GetString());
        Assert.Equal("https://api.example.pe/v1", rows[1].GetProperty("oldValue").GetString());
        Assert.All(rows, row => Assert.Equal(email, row.GetProperty("changedBy").GetString()));
        Assert.Equal("https://api.example.pe/v1", await fixture.ScalarAsync<string>("SELECT JSON_VALUE(settings, '$.apiUrl') FROM radar.sources WHERE code = @code", ("@code", code)));
    }

    [Fact]
    public async Task delete_of_an_address_that_never_changed_changes_nothing()
    {
        var (caller, code) = await SeedAsync("noop");
        var email = await SeedUserAsync("Admin", "noop", caller.Tenant);
        using var http = fixture.Factory.CreateClient();

        using var response = await http.SendAsync(As(email, caller, HttpMethod.Delete, $"/api/v1/admin/sources/{code}/endpoints/apiUrl"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True((await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("isDefault").GetBoolean());
        Assert.Equal(0, await fixture.ScalarAsync<int>("SELECT COUNT(*) FROM radar.source_changes WHERE source_code = @code", ("@code", code)));
    }

    [Fact]
    public async Task a_stale_if_match_is_rejected_with_412()
    {
        var (caller, code) = await SeedAsync("etag");
        var email = await SeedUserAsync("Admin", "etag", caller.Tenant);
        using var http = fixture.Factory.CreateClient();

        using var response = await http.SendAsync(As(email, caller, HttpMethod.Put, $"/api/v1/admin/sources/{code}/endpoints/apiUrl", """{"url":"https://api.example.pe/v2"}""", "\"00\""));

        Assert.Equal(HttpStatusCode.PreconditionFailed, response.StatusCode);
    }

    [Fact]
    public async Task the_settings_patch_records_what_it_changes_and_masks_secrets_and_identifiers()
    {
        var (caller, code) = await SeedAsync("patch");
        var admin = await SeedUserAsync("Admin", "patch", caller.Tenant);
        var operatorEmail = await SeedUserAsync("Operator", "patch-op", caller.Tenant);
        using var http = fixture.Factory.CreateClient();

        using var patched = await http.SendAsync(As(admin, caller, HttpMethod.Patch, $"/api/v1/admin/sources/{code}", """{"settings":{"apiUrl":"https://api.example.pe/v3","tokenUrl":"https://api.example.pe/token","password":"n3w-secret","username":"other-user","clientId":"********","maxSanctions":20}}"""));
        using var all = await http.SendAsync(As(admin, caller, HttpMethod.Get, $"/api/v1/admin/sources/{code}/changes"));
        using var forOperator = await http.SendAsync(As(operatorEmail, caller, HttpMethod.Get, $"/api/v1/sources/{code}/endpoints/changes"));
        using var list = await http.SendAsync(As(admin, caller, HttpMethod.Get, "/api/v1/admin/sources"));
        var changes = await all.Content.ReadAsStringAsync();
        var rows = JsonDocument.Parse(changes).RootElement.GetProperty("content").EnumerateArray().ToDictionary(row => row.GetProperty("key").GetString()!);
        var shown = JsonDocument.Parse(await list.Content.ReadAsStringAsync()).RootElement.EnumerateArray().Single(source => source.GetProperty("code").GetString() == code).GetProperty("settings");

        Assert.Equal(HttpStatusCode.OK, patched.StatusCode);
        Assert.Equal(["apiUrl", "password", "username"], rows.Keys.Order(StringComparer.Ordinal));
        Assert.Equal("https://api.example.pe/v3", rows["apiUrl"].GetProperty("newValue").GetString());
        Assert.Equal("********", rows["password"].GetProperty("oldValue").GetString());
        Assert.Equal("********", rows["password"].GetProperty("newValue").GetString());
        Assert.Equal("********", rows["username"].GetProperty("newValue").GetString());
        foreach (var secret in new[] { "s3cret-pw", "n3w-secret", "ind-user", "other-user", "cid-42" })
        {
            Assert.DoesNotContain(secret, changes, StringComparison.Ordinal);
            Assert.DoesNotContain(secret, shown.GetRawText(), StringComparison.Ordinal);
        }

        Assert.Equal("********", shown.GetProperty("username").GetString());
        Assert.Equal("********", shown.GetProperty("clientId").GetString());
        var operatorRows = (await forOperator.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("content").EnumerateArray().Select(row => row.GetProperty("key").GetString()).ToList();
        Assert.Equal(["apiUrl"], operatorRows);
        Assert.Equal("cid-42", await fixture.ScalarAsync<string>("SELECT JSON_VALUE(settings, '$.clientId') FROM radar.sources WHERE code = @code", ("@code", code)));
    }

    [Fact]
    public async Task the_history_is_paged()
    {
        var (caller, code) = await SeedAsync("page");
        var admin = await SeedUserAsync("Admin", "page", caller.Tenant);
        using var http = fixture.Factory.CreateClient();
        foreach (var version in new[] { "v2", "v3", "v4" })
        {
            using var _ = await http.SendAsync(As(admin, caller, HttpMethod.Put, $"/api/v1/admin/sources/{code}/endpoints/apiUrl", $$"""{"url":"https://api.example.pe/{{version}}"}"""));
        }

        using var first = await http.SendAsync(As(admin, caller, HttpMethod.Get, $"/api/v1/admin/sources/{code}/changes?page=0&size=2"));
        var page = await first.Content.ReadFromJsonAsync<JsonElement>();

        Assert.Equal(2, page.GetProperty("content").GetArrayLength());
        Assert.Equal("https://api.example.pe/v4", page.GetProperty("content")[0].GetProperty("newValue").GetString());
    }

    [Fact]
    public async Task the_catalog_carries_the_official_site_of_a_source()
    {
        var caller = await fixture.SeedTenantAsync($"site-{Guid.NewGuid().ToString("N")[..6]}");
        var email = await SeedUserAsync("Client", "site", caller.Tenant);
        using var http = fixture.Factory.CreateClient();

        using var response = await http.SendAsync(As(email, caller, HttpMethod.Get, "/api/v1/sources"));
        var ofac = (await response.Content.ReadFromJsonAsync<JsonElement>()).EnumerateArray().Single(source => source.GetProperty("code").GetString() == "OFAC");

        Assert.Equal("https://ofac.treasury.gov/", ofac.GetProperty("websiteUrl").GetString());
    }

    private static HttpRequestMessage As(string email, (string Application, string Tenant) caller, HttpMethod method, string path, string? body = null, string? ifMatch = null)
    {
        var request = new HttpRequestMessage(method, path);
        if (body is not null)
        {
            request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        }

        request.Headers.Add("X-Radar-User", email);
        request.Headers.Add("X-Radar-Application", caller.Application);
        request.Headers.Add("X-Radar-Tenant", caller.Tenant);
        if (ifMatch is not null)
        {
            request.Headers.TryAddWithoutValidation("If-Match", ifMatch);
        }

        return request;
    }

    private async Task<((string Application, string Tenant) Caller, string Code)> SeedAsync(string suffix)
    {
        var caller = await fixture.SeedTenantAsync($"se-{suffix}-{Guid.NewGuid().ToString("N")[..6]}");
        var code = $"T{Guid.NewGuid():N}"[..14];
        await fixture.ScalarAsync<int>(
            """
            INSERT INTO radar.sources (id, code, name, description, country, category, execution_profile, subject_types, cache_ttl_hours, timeout_seconds, max_concurrency, payload_schema_version, settings, is_active, created_at, updated_at)
            VALUES (NEWID(), @code, @code, N'Test source', N'INT', N'Sanctions', N'Http', N'Person,Company', 24, 60, 1, 1, @settings, 0, SYSDATETIMEOFFSET(), SYSDATETIMEOFFSET());
            SELECT 1;
            """,
            ("@code", code),
            ("@settings", Settings));
        return (caller, code);
    }

    private async Task<string> SeedUserAsync(string role, string suffix, string tenant)
    {
        var email = $"{role.ToLowerInvariant()}.{suffix}.{Guid.NewGuid():N}@example.com";
        await fixture.ScalarAsync<int>(
            """
            DECLARE @id UNIQUEIDENTIFIER = NEWID();
            INSERT INTO radar.users (id, email, display_name, role, is_active, created_at, updated_at)
            VALUES (@id, @email, @email, @role, 1, SYSDATETIMEOFFSET(), SYSDATETIMEOFFSET());
            INSERT INTO radar.portal_user_tenants (user_id, tenant_id, linked_at)
            SELECT @id, t.id, SYSDATETIMEOFFSET() FROM radar.tenants t WHERE t.code = @tenant;
            SELECT 1;
            """,
            ("@email", email),
            ("@role", role),
            ("@tenant", tenant));
        return email;
    }
}
