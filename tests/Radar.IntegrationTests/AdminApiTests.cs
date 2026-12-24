using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Radar.IntegrationTests.Infrastructure;

namespace Radar.IntegrationTests;

/// <summary>The semantics of the administration API: partial updates, entity tags and the user resource.</summary>
[Collection(RadarCollection.Name)]
public sealed class AdminApiTests(RadarFixture fixture)
{
    [Fact]
    public async Task patch_keeps_an_omitted_field_and_clears_a_null_one()
    {
        var caller = await fixture.SeedTenantAsync("adm-null");
        using var client = fixture.Factory.CreateClient();
        var path = $"/api/v1/admin/applications/{caller.Application}";

        using var set = await client.SendAsync(Admin(caller, HttpMethod.Patch, path, """{"entraAppId":"11111111-2222-3333-4444-555555555555","webhookSecretRef":"demo"}"""));
        Assert.True(set.StatusCode == HttpStatusCode.OK, await set.Content.ReadAsStringAsync());

        using var renamed = await client.SendAsync(Admin(caller, HttpMethod.Patch, path, """{"name":"Renamed"}"""));
        var kept = await renamed.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("11111111-2222-3333-4444-555555555555", kept.GetProperty("entraAppId").GetString());

        using var cleared = await client.SendAsync(Admin(caller, HttpMethod.Patch, path, """{"entraAppId":null}"""));
        var after = await cleared.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(JsonValueKind.Null, after.GetProperty("entraAppId").ValueKind);
        Assert.Equal("demo", after.GetProperty("webhookSecretRef").GetString());
    }

    [Fact]
    public async Task a_stale_if_match_is_rejected_with_412_and_the_current_etag_succeeds()
    {
        var caller = await fixture.SeedTenantAsync("adm-etag");
        using var client = fixture.Factory.CreateClient();
        var path = $"/api/v1/admin/tenants/{caller.Tenant}";

        using var read = await client.SendAsync(Admin(caller, HttpMethod.Get, path, null));
        var etag = read.Headers.ETag!.Tag;
        Assert.Equal($"\"{(await read.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("version").GetString()}\"", etag);

        using var first = await client.SendAsync(Admin(caller, HttpMethod.Patch, path, """{"name":"First"}""", etag));
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);

        using var stale = await client.SendAsync(Admin(caller, HttpMethod.Patch, path, """{"name":"Second"}""", etag));
        Assert.Equal(HttpStatusCode.PreconditionFailed, stale.StatusCode);
        Assert.Equal("PRECONDITION_FAILED", (await stale.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());

        using var withoutHeader = await client.SendAsync(Admin(caller, HttpMethod.Patch, path, """{"name":"Third"}"""));
        Assert.Equal(HttpStatusCode.OK, withoutHeader.StatusCode);
    }

    [Fact]
    public async Task the_call_log_of_an_unknown_execution_is_a_404()
    {
        var caller = await fixture.SeedTenantAsync("adm-calls");
        using var client = fixture.Factory.CreateClient();

        using var response = await client.SendAsync(Admin(caller, HttpMethod.Get, $"/api/v1/admin/executions/{Guid.NewGuid()}/calls", null));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task the_application_catalog_lists_the_master_applications()
    {
        var caller = await fixture.SeedTenantAsync("adm-catalog");
        using var client = fixture.Factory.CreateClient();

        using var response = await client.SendAsync(Admin(caller, HttpMethod.Get, "/api/v1/admin/application-catalog", null));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var codes = (await response.Content.ReadFromJsonAsync<JsonElement>()).EnumerateArray().Select(e => e.GetProperty("code").GetString()).ToList();
        Assert.Contains("ihub-ai", codes);
        Assert.Contains("integrity-plus", codes);
        Assert.Contains("radar-internal", codes);
    }

    [Fact]
    public async Task an_application_of_the_master_keeps_its_description_and_can_be_deactivated()
    {
        var caller = await fixture.SeedTenantAsync("adm-master");
        using var client = fixture.Factory.CreateClient();

        using var created = await client.SendAsync(Admin(caller, HttpMethod.Post, "/api/v1/admin/applications", """{"code":"adm-master-app","name":"Master app","description":"Aplicacion de prueba"}"""));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal("Aplicacion de prueba", (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("description").GetString());

        using var renamed = await client.SendAsync(Admin(caller, HttpMethod.Patch, "/api/v1/admin/applications/adm-master-app", """{"name":"Master renamed","isActive":false}"""));
        var after = await renamed.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Aplicacion de prueba", after.GetProperty("description").GetString());
        Assert.False(after.GetProperty("isActive").GetBoolean());

        using var cleared = await client.SendAsync(Admin(caller, HttpMethod.Patch, "/api/v1/admin/applications/adm-master-app", """{"description":""}"""));
        Assert.Equal(JsonValueKind.Null, (await cleared.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("description").ValueKind);
    }

    [Fact]
    public async Task a_created_user_is_readable_at_its_location()
    {
        var caller = await fixture.SeedTenantAsync("adm-user");
        using var client = fixture.Factory.CreateClient();

        using var created = await client.SendAsync(Admin(caller, HttpMethod.Post, "/api/v1/admin/users", """{"email":"adm-user@example.test","displayName":"Adm User","role":"Operator"}"""));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        using var read = await client.SendAsync(Admin(caller, HttpMethod.Get, created.Headers.Location!.ToString(), null));
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        Assert.Equal("adm-user@example.test", (await read.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("email").GetString());
    }

    [Fact]
    public async Task a_client_invited_without_a_client_is_rejected_and_with_one_is_bound_to_it()
    {
        var caller = await fixture.SeedTenantAsync("adm-cli");
        using var client = fixture.Factory.CreateClient();

        using var without = await client.SendAsync(Admin(caller, HttpMethod.Post, "/api/v1/admin/users", """{"email":"adm-cli-a@example.test","role":"Client"}"""));
        Assert.Equal(HttpStatusCode.BadRequest, without.StatusCode);

        using var unknown = await client.SendAsync(Admin(caller, HttpMethod.Post, "/api/v1/admin/users", """{"email":"adm-cli-b@example.test","role":"Client","tenants":["no-such-client"]}"""));
        Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);

        using var created = await client.SendAsync(Admin(caller, HttpMethod.Post, "/api/v1/admin/users", $$"""{"email":"adm-cli-c@example.test","role":"Client","tenants":["{{caller.Tenant}}"]}"""));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var body = await created.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Client", body.GetProperty("role").GetString());
        Assert.Equal([caller.Tenant], body.GetProperty("tenants").EnumerateArray().Select(tenant => tenant.GetString()));
    }

    private static HttpRequestMessage Admin((string Application, string Tenant) caller, HttpMethod method, string path, string? body, string? ifMatch = null)
    {
        var request = new HttpRequestMessage(method, path);
        if (body is not null)
        {
            request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        }

        request.Headers.Add("X-Radar-Application", caller.Application);
        request.Headers.Add("X-Radar-Tenant", caller.Tenant);
        request.Headers.Add("X-Radar-Roles", "Tenants.Manage");
        if (ifMatch is not null)
        {
            request.Headers.TryAddWithoutValidation("If-Match", ifMatch);
        }

        return request;
    }
}
