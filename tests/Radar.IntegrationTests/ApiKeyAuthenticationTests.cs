using System.Diagnostics.Metrics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Radar.IntegrationTests.Infrastructure;

namespace Radar.IntegrationTests;

/// <summary>Authentication of applications with <c>X-Api-Key</c> (ADR 0013): what a key can do, what it never can, and the 401 of everything else.</summary>
[Collection(RadarCollection.Name)]
public sealed class ApiKeyAuthenticationTests(RadarFixture fixture)
{
    [Fact]
    public async Task a_valid_key_creates_and_reads_a_screening_of_its_application()
    {
        var caller = await fixture.SeedTenantAsync($"ak-ok-{Guid.NewGuid():N}"[..30]);
        var key = await fixture.SeedApiKeyAsync(caller.Application);
        using var client = fixture.ApiKeysFactory.CreateClient();

        using var created = await client.SendAsync(WithKey(HttpMethod.Post, "/api/v1/screenings", key, caller.Tenant, Body("ak-ref-1")));
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        using var detail = await client.SendAsync(WithKey(HttpMethod.Get, $"/api/v1/screenings/{id}", key, caller.Tenant));
        using var results = await client.SendAsync(WithKey(HttpMethod.Get, $"/api/v1/screenings/{id}/results", key, caller.Tenant));
        using var byReference = await client.SendAsync(WithKey(HttpMethod.Get, "/api/v1/screenings?externalReference=ak-ref-1", key, caller.Tenant));

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal(HttpStatusCode.OK, detail.StatusCode);
        Assert.Equal(caller.Application, (await detail.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("application").GetString());
        Assert.Equal(HttpStatusCode.OK, results.StatusCode);
        Assert.Contains(id.ToString(), await byReference.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task using_a_key_records_its_last_use_at_most_every_five_minutes()
    {
        var caller = await fixture.SeedTenantAsync($"ak-used-{Guid.NewGuid():N}"[..30]);
        var recent = DateTimeOffset.UtcNow.AddMinutes(-1);
        var fresh = await fixture.SeedApiKeyAsync(caller.Application, lastUsedAt: recent);
        var stale = await fixture.SeedApiKeyAsync(caller.Application, lastUsedAt: DateTimeOffset.UtcNow.AddMinutes(-10));
        using var client = fixture.ApiKeysFactory.CreateClient();

        using var withFresh = await client.SendAsync(WithKey(HttpMethod.Get, "/api/v1/screenings", fresh, caller.Tenant));
        using var withStale = await client.SendAsync(WithKey(HttpMethod.Get, "/api/v1/screenings", stale, caller.Tenant));

        Assert.Equal(HttpStatusCode.OK, withFresh.StatusCode);
        Assert.Equal(HttpStatusCode.OK, withStale.StatusCode);
        Assert.Equal(recent, await LastUsedAsync(fresh), TimeSpan.FromSeconds(1));
        Assert.True(await LastUsedAsync(stale) > DateTimeOffset.UtcNow.AddMinutes(-1));
    }

    [Theory]
    [InlineData("unknown")]
    [InlineData("revoked")]
    [InlineData("expired")]
    [InlineData("malformed")]
    public async Task a_key_that_is_not_valid_gets_the_same_401_and_counts_its_reason(string reason)
    {
        var caller = await fixture.SeedTenantAsync($"ak-{reason}-{Guid.NewGuid():N}"[..30]);
        var key = reason switch
        {
            "revoked" => await fixture.SeedApiKeyAsync(caller.Application, revoked: true),
            "expired" => await fixture.SeedApiKeyAsync(caller.Application, expiresIn: TimeSpan.FromMinutes(-1)),
            "malformed" => "not-a-key",
            _ => Radar.Api.Admin.ApiKeySecrets.Generate().Key,
        };
        var failures = new List<string>();
        using var listener = ListenToFailures(failures);
        using var client = fixture.ApiKeysFactory.CreateClient();

        using var response = await client.SendAsync(WithKey(HttpMethod.Get, "/api/v1/screenings", key, caller.Tenant));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.DoesNotContain(key, await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Equal([reason], failures);
    }

    [Fact]
    public async Task a_key_with_a_wrong_secret_for_an_existing_id_is_unknown()
    {
        var caller = await fixture.SeedTenantAsync($"ak-wrong-{Guid.NewGuid():N}"[..30]);
        var key = await fixture.SeedApiKeyAsync(caller.Application);
        var forged = key[..^1] + (key[^1] == 'A' ? 'B' : 'A');
        var failures = new List<string>();
        using var listener = ListenToFailures(failures);
        using var client = fixture.ApiKeysFactory.CreateClient();

        using var response = await client.SendAsync(WithKey(HttpMethod.Get, "/api/v1/screenings", forged, caller.Tenant));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(["unknown"], failures);
    }

    [Fact]
    public async Task with_the_option_off_a_valid_key_gets_401()
    {
        var caller = await fixture.SeedTenantAsync($"ak-off-{Guid.NewGuid():N}"[..30]);
        var key = await fixture.SeedApiKeyAsync(caller.Application);
        using var client = fixture.Factory.CreateClient();

        // In development the header handler owns X-Api-Key; a Radar key is not one of its configured keys.
        using var response = await client.SendAsync(WithKey(HttpMethod.Get, "/api/v1/screenings", key, caller.Tenant));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task both_a_bearer_token_and_a_key_get_401()
    {
        var caller = await fixture.SeedTenantAsync($"ak-both-{Guid.NewGuid():N}"[..30]);
        var key = await fixture.SeedApiKeyAsync(caller.Application);
        using var client = fixture.ApiKeysFactory.CreateClient();
        using var request = WithKey(HttpMethod.Get, "/api/v1/screenings", key, caller.Tenant);
        request.Headers.Add("Authorization", "Bearer something");

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task without_credentials_the_request_keeps_the_existing_scheme()
    {
        var caller = await fixture.SeedTenantAsync($"ak-none-{Guid.NewGuid():N}"[..30]);
        using var client = fixture.ApiKeysFactory.CreateClient();

        // Entra path unchanged: no X-Api-Key means the scheme that was active before (here, the development headers).
        using var response = await client.SendAsync(Screenings.Get(caller.Application, caller.Tenant, "/api/v1/screenings"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("/api/v1/admin/applications")]
    [InlineData("/api/v1/admin/tenants")]
    [InlineData("/api/v1/admin/sources")]
    public async Task a_key_never_reaches_the_admin_endpoints_even_with_forged_admin_roles(string path)
    {
        var caller = await fixture.SeedTenantAsync($"ak-admin-{Guid.NewGuid():N}"[..30]);
        var key = await fixture.SeedApiKeyAsync(caller.Application, roles: "Tenants.Manage,Sources.Manage,Screenings.Read");
        using var client = fixture.ApiKeysFactory.CreateClient();

        using var response = await client.SendAsync(WithKey(HttpMethod.Get, path, key, caller.Tenant));

        Assert.Contains(response.StatusCode, new[] { HttpStatusCode.Unauthorized, HttpStatusCode.Forbidden });
    }

    [Theory]
    [InlineData("/api/v1/dashboard")]
    [InlineData("/api/v1/suppliers")]
    [InlineData("/api/v1/monitoring/runs")]
    [InlineData("/api/v1/notifications")]
    [InlineData("/api/v1/sources")]
    [InlineData("/api/v1/tenant")]
    [InlineData("/api/v1/me")]
    public async Task a_key_is_denied_by_default_on_every_endpoint_that_did_not_opt_in(string path)
    {
        var caller = await fixture.SeedTenantAsync($"ak-closed-{Guid.NewGuid():N}"[..30]);
        var key = await fixture.SeedApiKeyAsync(caller.Application, roles: "Screenings.Create,Screenings.Read,Sources.Select");
        using var client = fixture.ApiKeysFactory.CreateClient();

        using var withKey = await client.SendAsync(WithKey(HttpMethod.Get, path, key, caller.Tenant));
        using var withEntra = await client.SendAsync(Screenings.Get(caller.Application, caller.Tenant, path));

        Assert.Equal(HttpStatusCode.Forbidden, withKey.StatusCode);
        Assert.Contains("API_KEY_NOT_ALLOWED", await withKey.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, withEntra.StatusCode);
    }

    [Theory]
    [InlineData("POST", "/api/v1/notifications/{0}/archive")]
    [InlineData("POST", "/api/v1/notifications/{0}/unarchive")]
    [InlineData("GET", "/api/v1/admin/notifications")]
    [InlineData("GET", "/api/v1/admin/notifications/unread-counts")]
    public async Task a_key_is_denied_on_the_notification_actions_that_did_not_opt_in(string method, string template)
    {
        var caller = await fixture.SeedTenantAsync($"ak-notif-{Guid.NewGuid():N}"[..30]);
        var key = await fixture.SeedApiKeyAsync(caller.Application, roles: "Screenings.Create,Screenings.Read,Sources.Select");
        using var client = fixture.ApiKeysFactory.CreateClient();

        using var response = await client.SendAsync(WithKey(new HttpMethod(method), string.Format(System.Globalization.CultureInfo.InvariantCulture, template, Guid.NewGuid()), key, caller.Tenant));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task a_key_cannot_download_the_screening_report()
    {
        var caller = await fixture.SeedTenantAsync($"ak-report-{Guid.NewGuid():N}"[..30]);
        var key = await fixture.SeedApiKeyAsync(caller.Application);
        using var client = fixture.ApiKeysFactory.CreateClient();

        using var response = await client.SendAsync(WithKey(HttpMethod.Get, $"/api/v1/screenings/{Guid.NewGuid()}/report.pdf", key, caller.Tenant));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task a_key_downloads_the_evidence_of_its_own_application_only()
    {
        var mine = await fixture.SeedTenantAsync($"ak-ev-{Guid.NewGuid():N}"[..30]);
        var otherApplication = await fixture.SeedSiblingApplicationAsync(mine.Tenant, $"ak-evs-{Guid.NewGuid():N}"[..30]);
        var myKey = await fixture.SeedApiKeyAsync(mine.Application);
        var otherKey = await fixture.SeedApiKeyAsync(otherApplication);
        using var client = fixture.ApiKeysFactory.CreateClient();
        using var created = await client.SendAsync(WithKey(HttpMethod.Post, "/api/v1/screenings", otherKey, mine.Tenant, Body("ak-ev-ref")));
        var screeningId = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        var evidenceId = await fixture.SeedEvidenceAsync(screeningId, mine.Tenant);

        using var theirs = await client.SendAsync(WithKey(HttpMethod.Get, $"/api/v1/evidences/{evidenceId}/content", myKey, mine.Tenant));
        using var owner = await client.SendAsync(WithKey(HttpMethod.Get, $"/api/v1/evidences/{evidenceId}/content", otherKey, mine.Tenant));
        // Entra and portal callers still read every evidence of the tenant.
        using var entra = await client.SendAsync(Screenings.Get(mine.Application, mine.Tenant, $"/api/v1/evidences/{evidenceId}/content"));

        Assert.Equal(HttpStatusCode.NotFound, theirs.StatusCode);
        Assert.Equal(HttpStatusCode.OK, owner.StatusCode);
        Assert.Equal(HttpStatusCode.OK, entra.StatusCode);
    }

    [Fact]
    public async Task a_key_downloads_the_evidence_of_a_cached_result_its_screening_reused()
    {
        var mine = await fixture.SeedTenantAsync($"ak-cache-{Guid.NewGuid():N}"[..30]);
        var producer = await fixture.SeedSiblingApplicationAsync(mine.Tenant, $"ak-cp-{Guid.NewGuid():N}"[..30]);
        var third = await fixture.SeedSiblingApplicationAsync(mine.Tenant, $"ak-c3-{Guid.NewGuid():N}"[..30]);
        var consumerKey = await fixture.SeedApiKeyAsync(mine.Application);
        var producerKey = await fixture.SeedApiKeyAsync(producer);
        var thirdKey = await fixture.SeedApiKeyAsync(third);
        using var client = fixture.ApiKeysFactory.CreateClient();
        using var produced = await client.SendAsync(WithKey(HttpMethod.Post, "/api/v1/screenings", producerKey, mine.Tenant, Body("ak-cache-a")));
        using var consumed = await client.SendAsync(WithKey(HttpMethod.Post, "/api/v1/screenings", consumerKey, mine.Tenant, Body("ak-cache-b")));
        var producedId = (await produced.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        var consumedId = (await consumed.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        var evidenceId = await fixture.SeedEvidenceAsync(producedId, mine.Tenant);
        await fixture.ReuseResultOfEvidenceAsync(consumedId, evidenceId);
        var path = $"/api/v1/evidences/{evidenceId}/content";

        using var consumer = await client.SendAsync(WithKey(HttpMethod.Get, path, consumerKey, mine.Tenant));
        using var producing = await client.SendAsync(WithKey(HttpMethod.Get, path, producerKey, mine.Tenant));
        using var unrelated = await client.SendAsync(WithKey(HttpMethod.Get, path, thirdKey, mine.Tenant));

        Assert.Equal(HttpStatusCode.OK, consumer.StatusCode);
        Assert.Equal(HttpStatusCode.OK, producing.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, unrelated.StatusCode);
    }

    [Fact]
    public async Task a_key_with_sources_select_replaces_the_sources_of_its_application()
    {
        var caller = await fixture.SeedTenantAsync($"ak-src-{Guid.NewGuid():N}"[..30]);
        var key = await fixture.SeedApiKeyAsync(caller.Application, roles: "Sources.Select");
        using var client = fixture.ApiKeysFactory.CreateClient();
        using var request = WithKey(HttpMethod.Put, "/api/v1/tenant/sources", key, caller.Tenant, """{"sources":["OFAC"]}""");

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
    [Fact]
    public async Task a_key_cannot_act_for_a_tenant_not_linked_to_its_application()
    {
        var a = await fixture.SeedTenantAsync($"ak-la-{Guid.NewGuid():N}"[..30]);
        var b = await fixture.SeedTenantAsync($"ak-lb-{Guid.NewGuid():N}"[..30]);
        var key = await fixture.SeedApiKeyAsync(a.Application);
        using var client = fixture.ApiKeysFactory.CreateClient();

        using var response = await client.SendAsync(WithKey(HttpMethod.Get, "/api/v1/screenings", key, b.Tenant));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task a_key_of_an_inactive_application_gets_403()
    {
        var caller = await fixture.SeedTenantAsync($"ak-inactive-{Guid.NewGuid():N}"[..30]);
        var key = await fixture.SeedApiKeyAsync(caller.Application);
        await fixture.ScalarAsync<int>("UPDATE radar.applications SET is_active = 0 WHERE code = @code; SELECT 1", ("@code", caller.Application));
        using var client = fixture.ApiKeysFactory.CreateClient();

        using var response = await client.SendAsync(WithKey(HttpMethod.Get, "/api/v1/screenings", key, caller.Tenant));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Contains("APPLICATION_NOT_REGISTERED", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task a_key_does_not_see_the_screenings_of_another_application_of_the_same_tenant()
    {
        var mine = await fixture.SeedTenantAsync($"ak-iso-{Guid.NewGuid():N}"[..30]);
        var otherApplication = await fixture.SeedSiblingApplicationAsync(mine.Tenant, $"ak-sib-{Guid.NewGuid():N}"[..30]);
        var myKey = await fixture.SeedApiKeyAsync(mine.Application);
        var otherKey = await fixture.SeedApiKeyAsync(otherApplication);
        using var client = fixture.ApiKeysFactory.CreateClient();

        using var created = await client.SendAsync(WithKey(HttpMethod.Post, "/api/v1/screenings", otherKey, mine.Tenant, Body("ak-shared-ref")));
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        using var list = await client.SendAsync(WithKey(HttpMethod.Get, "/api/v1/screenings", myKey, mine.Tenant));
        using var byReference = await client.SendAsync(WithKey(HttpMethod.Get, "/api/v1/screenings?externalReference=ak-shared-ref", myKey, mine.Tenant));
        using var detail = await client.SendAsync(WithKey(HttpMethod.Get, $"/api/v1/screenings/{id}", myKey, mine.Tenant));
        using var results = await client.SendAsync(WithKey(HttpMethod.Get, $"/api/v1/screenings/{id}/results", myKey, mine.Tenant));
        using var cancel = await client.SendAsync(WithKey(HttpMethod.Post, $"/api/v1/screenings/{id}/cancel", myKey, mine.Tenant));
        using var owner = await client.SendAsync(WithKey(HttpMethod.Get, $"/api/v1/screenings/{id}", otherKey, mine.Tenant));
        // Entra and portal callers still see the whole tenant.
        using var entra = await client.SendAsync(Screenings.Get(mine.Application, mine.Tenant, $"/api/v1/screenings/{id}"));

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.DoesNotContain(id.ToString(), await list.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.DoesNotContain(id.ToString(), await byReference.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.NotFound, detail.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, results.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, cancel.StatusCode);
        Assert.Equal(HttpStatusCode.OK, owner.StatusCode);
        Assert.Equal(HttpStatusCode.OK, entra.StatusCode);
    }

    private async Task<DateTimeOffset> LastUsedAsync(string key) =>
        await fixture.ScalarAsync<DateTimeOffset>("SELECT last_used_at FROM radar.application_api_keys WHERE key_id = @id", ("@id", key.Split('_')[1]));

    private static MeterListener ListenToFailures(List<string> reasons)
    {
        var listener = new MeterListener
        {
            InstrumentPublished = (instrument, meterListener) =>
            {
                if (instrument.Name == "radar.auth.api_key.failures")
                {
                    meterListener.EnableMeasurementEvents(instrument);
                }
            },
        };
        listener.SetMeasurementEventCallback<long>((_, _, tags, _) =>
        {
            foreach (var tag in tags)
            {
                if (tag.Key == "reason")
                {
                    lock (reasons)
                    {
                        reasons.Add((string)tag.Value!);
                    }
                }
            }
        });
        listener.Start();
        return listener;
    }

    private static string Body(string externalReference) =>
        JsonSerializer.Serialize(new { externalReference, subject = new { name = "Api Key Subject SA", type = "Company", country = "PE", taxId = "20100070970" } });

    private static HttpRequestMessage WithKey(HttpMethod method, string path, string key, string tenant, string? body = null)
    {
        var request = new HttpRequestMessage(method, path);
        if (body is not null)
        {
            request.Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json");
        }

        request.Headers.Add("X-Api-Key", key);
        request.Headers.Add("X-Radar-Tenant", tenant);
        return request;
    }
}
