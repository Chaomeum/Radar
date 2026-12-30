using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Radar.Contracts;
using Radar.IntegrationTests.Infrastructure;

namespace Radar.IntegrationTests;

/// <summary>The screening reports how many sources the tenant chose and which ones did not apply to the subject.</summary>
[Collection(RadarCollection.Name)]
public sealed class ScreeningNotApplicableTests(RadarFixture fixture)
{
    private static readonly Guid SunatSourceId = Guid.Parse("50000000-0000-4000-8000-000000000003");

    [Theory]
    [InlineData("Custom")]
    [InlineData("Exhaustive")]
    public async Task expanded_search_preserves_country_and_sends_no_foreign_document_to_finra(string scope)
    {
        var caller = await fixture.SeedTenantAsync($"scope-{scope.ToLowerInvariant()}");
        await fixture.ScalarAsync<int>(
            """
            INSERT INTO radar.tenant_sources (application_id, tenant_id, source_id, selected_at)
            SELECT a.id, t.id, s.id, SYSDATETIMEOFFSET()
            FROM radar.applications a, radar.tenants t, radar.sources s
            WHERE a.code = @application AND t.code = @tenant AND s.code IN (N'FINRA', N'SECOP');
            SELECT @@ROWCOUNT;
            """,
            ("@application", caller.Application),
            ("@tenant", caller.Tenant));
        using var client = fixture.Factory.CreateClient();
        using var request = Screenings.Get(caller.Application, caller.Tenant, "/api/v1/screenings");
        request.Method = HttpMethod.Post;
        request.Content = JsonContent.Create(new
        {
            scope,
            sources = scope == "Custom" ? new[] { "FINRA", "SECOP" } : null,
            subject = new { name = "Example Company", type = "Company", country = "PE", taxId = "20100070970" },
        });
        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var detail = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(scope, detail.GetProperty("scope").GetString());
        Assert.Equal(scope == "Custom" ? 1 : 2, detail.GetProperty("searches").GetArrayLength());
        Assert.Equal("SECOP", Assert.Single(detail.GetProperty("notApplicable").EnumerateArray()).GetProperty("source").GetString());
        var message = await fixture.ScalarAsync<string>(
            """
            SELECT om.payload FROM radar.outbox_messages om
            JOIN radar.source_searches ss ON ss.id = om.source_search_id
            JOIN radar.sources s ON s.id = ss.source_id
            WHERE ss.screening_request_id = @id AND s.code = N'FINRA'
            """,
            ("@id", detail.GetProperty("id").GetGuid()));
        var subject = ContractJson.Deserialize<SearchRequestedMessage>(message).Subject;
        Assert.Equal("PE", subject.Country);
        Assert.Null(subject.TaxId);
    }

    [Fact]
    public async Task the_detail_lists_the_chosen_sources_that_do_not_apply_to_the_subject()
    {
        var caller = await fixture.SeedTenantAsync("napp");
        await fixture.ScalarAsync<int>(
            """
            INSERT INTO radar.tenant_sources (application_id, tenant_id, source_id, selected_at)
            SELECT a.id, t.id, @sourceId, SYSDATETIMEOFFSET()
            FROM radar.applications a CROSS JOIN radar.tenants t WHERE a.code = @application AND t.code = @tenant;
            SELECT 1;
            """,
            ("@sourceId", SunatSourceId),
            ("@application", caller.Application),
            ("@tenant", caller.Tenant));
        using var client = fixture.Factory.CreateClient();

        using var request = Screenings.Get(caller.Application, caller.Tenant, "/api/v1/screenings");
        request.Method = HttpMethod.Post;
        request.Content = JsonContent.Create(new
        {
            externalReference = "napp-1",
            subject = new { name = "Natural Person Example", type = "Person", country = "PE" },
        });
        using var created = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        using var read = await client.SendAsync(Screenings.Get(caller.Application, caller.Tenant, $"/api/v1/screenings/{id}"));
        var detail = await read.Content.ReadFromJsonAsync<JsonElement>();

        Assert.Equal(2, detail.GetProperty("selectedCount").GetInt32());
        Assert.Equal(1, detail.GetProperty("searches").GetArrayLength());
        using var results = await client.SendAsync(Screenings.Get(caller.Application, caller.Tenant, $"/api/v1/screenings/{id}/results"));
        Assert.Equal(HttpStatusCode.OK, results.StatusCode);
        var body = await results.Content.ReadFromJsonAsync<JsonElement>();
        foreach (var coverage in new[] { detail.GetProperty("coverage"), body.GetProperty("coverage") })
        {
            Assert.Equal(2, coverage.GetProperty("selected").GetInt32());
            Assert.Equal(1, coverage.GetProperty("excluded").GetInt32());
            Assert.Equal(1, coverage.GetProperty("planned").GetInt32());
            Assert.True(coverage.GetProperty("reconciled").GetBoolean());
        }

        var excluded = Assert.Single(detail.GetProperty("notApplicable").EnumerateArray());
        Assert.Equal("SUNAT", excluded.GetProperty("source").GetString());
        Assert.Equal("SubjectTypeNotSupported", excluded.GetProperty("reason").GetString());
    }
}
