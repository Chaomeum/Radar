using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Radar.IntegrationTests.Infrastructure;

namespace Radar.IntegrationTests;

/// <summary>The admin API for the API keys of an application: issuing shows the secret once, storage keeps only a hash, and the limits hold.</summary>
[Collection(RadarCollection.Name)]
public sealed class ApiKeysAdminTests(RadarFixture fixture)
{
    private const string Body = """{"roles":["Screenings.Create","Screenings.Read"],"expiresInDays":30}""";

    [Fact]
    public async Task issuing_a_key_returns_it_once_with_no_store_and_a_location()
    {
        var caller = await fixture.SeedTenantAsync($"key-issue-{Guid.NewGuid():N}"[..40]);
        using var client = fixture.Factory.CreateClient();

        using var response = await client.SendAsync(Send(caller, HttpMethod.Post, Path(caller), Body));
        var issued = await response.Content.ReadFromJsonAsync<JsonElement>();

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Contains("no-store", response.Headers.CacheControl!.ToString(), StringComparison.Ordinal);
        Assert.EndsWith($"{Path(caller)}/{issued.GetProperty("id").GetGuid()}", response.Headers.Location!.ToString(), StringComparison.Ordinal);
        var keyId = issued.GetProperty("keyId").GetString()!;
        Assert.Matches("^[a-z0-9]{8}$", keyId);
        Assert.Matches($"^rdr_{keyId}_[A-Za-z0-9_-]{{43}}$", issued.GetProperty("key").GetString());
        Assert.Equal(["Screenings.Create", "Screenings.Read"], issued.GetProperty("roles").EnumerateArray().Select(role => role.GetString()));
        Assert.True(issued.GetProperty("expiresAt").GetDateTimeOffset() > issued.GetProperty("createdAt").GetDateTimeOffset().AddDays(29));
    }

    [Fact]
    public async Task the_database_stores_only_the_sha256_of_the_key_and_the_list_never_shows_it()
    {
        var caller = await fixture.SeedTenantAsync($"key-hash-{Guid.NewGuid():N}"[..40]);
        using var client = fixture.Factory.CreateClient();
        using var response = await client.SendAsync(Send(caller, HttpMethod.Post, Path(caller), Body));
        var issued = await response.Content.ReadFromJsonAsync<JsonElement>();
        var key = issued.GetProperty("key").GetString()!;
        // The base64url secret may itself contain '_', so split on the first two separators only.
        var secret = key.Split('_', 3)[2];
        Assert.Equal(43, secret.Length);

        var stored = await fixture.ScalarAsync<string>("SELECT key_hash FROM radar.application_api_keys WHERE id = @id", ("@id", issued.GetProperty("id").GetGuid()));
        var matches = await fixture.ScalarAsync<int>("SELECT COUNT(*) FROM radar.application_api_keys WHERE CHARINDEX(@secret, key_hash) > 0 OR CHARINDEX(@secret, roles) > 0", ("@secret", secret));
        using var listed = await client.SendAsync(Send(caller, HttpMethod.Get, Path(caller), null));
        var text = await listed.Content.ReadAsStringAsync();

        Assert.Equal(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(key))), stored, ignoreCase: true);
        Assert.Equal(0, matches);
        Assert.DoesNotContain(secret, text, StringComparison.Ordinal);
        Assert.DoesNotContain("\"keyHash\"", text, StringComparison.Ordinal);
        var item = JsonDocument.Parse(text).RootElement[0];
        Assert.Equal("Active", item.GetProperty("status").GetString());
        Assert.Equal(issued.GetProperty("keyId").GetString(), item.GetProperty("keyId").GetString());
        Assert.False(string.IsNullOrWhiteSpace(item.GetProperty("createdBy").GetString()));
        Assert.Equal(JsonValueKind.Null, item.GetProperty("revokedAt").ValueKind);
        Assert.Equal(JsonValueKind.Null, item.GetProperty("lastUsedAt").ValueKind);
    }

    [Theory]
    [InlineData("""{"roles":[]}""")]
    [InlineData("""{}""")]
    [InlineData("""{"roles":["Nope"]}""")]
    [InlineData("""{"roles":["Tenants.Manage"]}""")]
    [InlineData("""{"roles":["Screenings.Read","Sources.Manage"]}""")]
    public async Task forbidden_or_missing_roles_are_rejected_with_400(string body)
    {
        var caller = await fixture.SeedTenantAsync($"key-roles-{Guid.NewGuid():N}"[..40]);
        using var client = fixture.Factory.CreateClient();

        using var response = await client.SendAsync(Send(caller, HttpMethod.Post, Path(caller), body));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("API_KEY_ROLE_NOT_ALLOWED", (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(366)]
    [InlineData(-5)]
    public async Task an_expiry_outside_1_to_365_days_is_a_validation_error(int days)
    {
        var caller = await fixture.SeedTenantAsync($"key-expiry-{Guid.NewGuid():N}"[..40]);
        using var client = fixture.Factory.CreateClient();

        using var response = await client.SendAsync(Send(caller, HttpMethod.Post, Path(caller), $$"""{"roles":["Screenings.Read"],"expiresInDays":{{days}}}"""));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("INVALID_FIELD", (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
    }

    [Fact]
    public async Task the_expiry_defaults_to_180_days_and_365_is_accepted()
    {
        var caller = await fixture.SeedTenantAsync($"key-default-{Guid.NewGuid():N}"[..40]);
        using var client = fixture.Factory.CreateClient();

        using var defaulted = await client.SendAsync(Send(caller, HttpMethod.Post, Path(caller), """{"roles":["Sources.Select"]}"""));
        using var maximum = await client.SendAsync(Send(caller, HttpMethod.Post, Path(caller), """{"roles":["Sources.Select"],"expiresInDays":365}"""));

        var first = await defaulted.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(180, Math.Round((first.GetProperty("expiresAt").GetDateTimeOffset() - first.GetProperty("createdAt").GetDateTimeOffset()).TotalDays));
        Assert.Equal(HttpStatusCode.Created, maximum.StatusCode);
    }

    [Fact]
    public async Task a_third_active_key_is_a_conflict_until_one_is_revoked()
    {
        var caller = await fixture.SeedTenantAsync($"key-limit-{Guid.NewGuid():N}"[..40]);
        using var client = fixture.Factory.CreateClient();
        using var first = await client.SendAsync(Send(caller, HttpMethod.Post, Path(caller), Body));
        using var second = await client.SendAsync(Send(caller, HttpMethod.Post, Path(caller), Body));
        var firstId = (await first.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        using var third = await client.SendAsync(Send(caller, HttpMethod.Post, Path(caller), Body));
        using var revoked = await client.SendAsync(Send(caller, HttpMethod.Delete, $"{Path(caller)}/{firstId}", null));
        using var afterRevoking = await client.SendAsync(Send(caller, HttpMethod.Post, Path(caller), Body));

        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, third.StatusCode);
        Assert.Equal("API_KEY_LIMIT_REACHED", (await third.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.NoContent, revoked.StatusCode);
        Assert.Equal(HttpStatusCode.Created, afterRevoking.StatusCode);
    }

    [Fact]
    public async Task revoking_is_idempotent_and_the_list_shows_newest_first_with_the_status()
    {
        var caller = await fixture.SeedTenantAsync($"key-revoke-{Guid.NewGuid():N}"[..40]);
        using var client = fixture.Factory.CreateClient();
        using var older = await client.SendAsync(Send(caller, HttpMethod.Post, Path(caller), Body));
        using var newer = await client.SendAsync(Send(caller, HttpMethod.Post, Path(caller), Body));
        var olderId = (await older.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        var newerId = (await newer.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        using var once = await client.SendAsync(Send(caller, HttpMethod.Delete, $"{Path(caller)}/{olderId}", null));
        using var twice = await client.SendAsync(Send(caller, HttpMethod.Delete, $"{Path(caller)}/{olderId}", null));
        using var listed = await client.SendAsync(Send(caller, HttpMethod.Get, Path(caller), null));

        Assert.Equal(HttpStatusCode.NoContent, once.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, twice.StatusCode);
        var items = (await listed.Content.ReadFromJsonAsync<JsonElement>()).EnumerateArray().ToList();
        Assert.Equal([newerId, olderId], items.Select(item => item.GetProperty("id").GetGuid()));
        Assert.Equal(["Active", "Revoked"], items.Select(item => item.GetProperty("status").GetString()));
        Assert.NotEqual(JsonValueKind.Null, items[1].GetProperty("revokedAt").ValueKind);
        Assert.False(string.IsNullOrWhiteSpace(items[1].GetProperty("revokedBy").GetString()));
    }

    [Fact]
    public async Task an_expired_key_is_listed_as_expired_and_does_not_count_as_active()
    {
        var caller = await fixture.SeedTenantAsync($"key-expired-{Guid.NewGuid():N}"[..40]);
        using var client = fixture.Factory.CreateClient();
        using var first = await client.SendAsync(Send(caller, HttpMethod.Post, Path(caller), Body));
        using var second = await client.SendAsync(Send(caller, HttpMethod.Post, Path(caller), Body));
        var id = (await first.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        await fixture.ScalarAsync<int>("UPDATE radar.application_api_keys SET expires_at = DATEADD(day, -1, SYSDATETIMEOFFSET()) WHERE id = @id; SELECT 1", ("@id", id));

        using var listed = await client.SendAsync(Send(caller, HttpMethod.Get, Path(caller), null));
        using var third = await client.SendAsync(Send(caller, HttpMethod.Post, Path(caller), Body));

        var statuses = (await listed.Content.ReadFromJsonAsync<JsonElement>()).EnumerateArray().Select(item => item.GetProperty("status").GetString()).ToList();
        Assert.Equal(["Active", "Expired"], statuses);
        Assert.Equal(HttpStatusCode.Created, third.StatusCode);
    }

    [Fact]
    public async Task a_key_of_another_application_or_an_unknown_application_is_404()
    {
        var owner = await fixture.SeedTenantAsync($"key-owner-{Guid.NewGuid():N}"[..40]);
        var other = await fixture.SeedTenantAsync($"key-other-{Guid.NewGuid():N}"[..40]);
        using var client = fixture.Factory.CreateClient();
        using var issued = await client.SendAsync(Send(owner, HttpMethod.Post, Path(owner), Body));
        var id = (await issued.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        using var foreign = await client.SendAsync(Send(owner, HttpMethod.Delete, $"{Path(other)}/{id}", null));
        using var missing = await client.SendAsync(Send(owner, HttpMethod.Delete, $"{Path(owner)}/{Guid.NewGuid()}", null));
        using var unknownList = await client.SendAsync(Send(owner, HttpMethod.Get, "/api/v1/admin/applications/no-such-app/api-keys", null));
        using var unknownIssue = await client.SendAsync(Send(owner, HttpMethod.Post, "/api/v1/admin/applications/no-such-app/api-keys", Body));

        Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, unknownList.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, unknownIssue.StatusCode);
        Assert.Equal(0, await fixture.ScalarAsync<int>("SELECT COUNT(*) FROM radar.application_api_keys WHERE id = @id AND revoked_at IS NOT NULL", ("@id", id)));
    }

    [Fact]
    public async Task a_caller_without_tenants_manage_gets_403()
    {
        var caller = await fixture.SeedTenantAsync($"key-forbidden-{Guid.NewGuid():N}"[..40]);
        using var client = fixture.Factory.CreateClient();
        using var request = Send(caller, HttpMethod.Get, Path(caller), null);
        request.Headers.Remove("X-Radar-Roles");
        request.Headers.Add("X-Radar-Roles", "Screenings.Read");

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    private static string Path((string Application, string Tenant) caller) => $"/api/v1/admin/applications/{caller.Application}/api-keys";

    private static HttpRequestMessage Send((string Application, string Tenant) caller, HttpMethod method, string path, string? body)
    {
        var request = new HttpRequestMessage(method, path);
        if (body is not null)
        {
            request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        }

        request.Headers.Add("X-Radar-Application", caller.Application);
        request.Headers.Add("X-Radar-Tenant", caller.Tenant);
        request.Headers.Add("X-Radar-Roles", "Tenants.Manage");
        return request;
    }
}
