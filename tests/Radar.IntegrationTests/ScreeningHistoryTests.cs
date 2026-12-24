using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Radar.IntegrationTests.Infrastructure;

namespace Radar.IntegrationTests;

/// <summary>The history of screenings: who ran each one, how it started, the document type and the server-side filters.</summary>
[Collection(RadarCollection.Name)]
public sealed class ScreeningHistoryTests(RadarFixture fixture)
{
    [Fact]
    public async Task the_list_filters_by_name_type_requester_and_origin_and_shows_the_actor_and_document_type()
    {
        var caller = await fixture.SeedTenantAsync("history");
        using var client = fixture.Factory.CreateClient();

        using var created = await client.SendAsync(Screenings.Create(caller.Application, caller.Tenant, "Historico Alfa SA", "hist-1"));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        var byName = await ListAsync(client, caller, "subjectName=alfa");
        Assert.Equal(1, byName.GetProperty("content").GetArrayLength());
        var item = byName.GetProperty("content")[0];
        Assert.Equal("Historico Alfa SA", item.GetProperty("subjectName").GetString());
        Assert.Equal("Manual", item.GetProperty("origin").GetString());
        Assert.False(string.IsNullOrWhiteSpace(item.GetProperty("requestedBy").GetString()));

        Assert.Equal(0, (await ListAsync(client, caller, "subjectName=zzz")).GetProperty("content").GetArrayLength());
        Assert.Equal(0, (await ListAsync(client, caller, "subjectType=Person")).GetProperty("content").GetArrayLength());
        Assert.Equal(1, (await ListAsync(client, caller, "subjectType=Company")).GetProperty("content").GetArrayLength());
        Assert.Equal(0, (await ListAsync(client, caller, "origin=Automatic")).GetProperty("content").GetArrayLength());
        Assert.Equal(0, (await ListAsync(client, caller, "requestedBy=nobody-here")).GetProperty("content").GetArrayLength());
        Assert.Equal(0, (await ListAsync(client, caller, "requestedFrom=2999-01-01T00:00:00Z")).GetProperty("content").GetArrayLength());
    }

    [Fact]
    public async Task the_document_type_is_stored_and_returned_with_the_subject()
    {
        var caller = await fixture.SeedTenantAsync("doctype");
        using var client = fixture.Factory.CreateClient();
        var request = Screenings.Get(caller.Application, caller.Tenant, "/api/v1/screenings");
        request.Method = HttpMethod.Post;
        request.Content = JsonContent.Create(new
        {
            externalReference = "doc-1",
            subject = new { name = "Doc Type SAC", type = "Company", country = "PE", taxId = "20100070970", documentType = "ruc" },
        });

        using var created = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var body = await created.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("RUC", body.GetProperty("subject").GetProperty("documentType").GetString());
    }

    private static async Task<JsonElement> ListAsync(HttpClient client, (string Application, string Tenant) caller, string query)
    {
        using var response = await client.SendAsync(Screenings.Get(caller.Application, caller.Tenant, $"/api/v1/screenings?{query}"));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }
}
