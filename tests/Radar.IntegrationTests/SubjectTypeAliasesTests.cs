using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Radar.IntegrationTests.Infrastructure;

namespace Radar.IntegrationTests;

/// <summary>The administration of the subject type aliases and their effect on request bodies, over real SQL Server.</summary>
[Collection(RadarCollection.Name)]
public sealed class SubjectTypeAliasesTests(RadarFixture fixture)
{
    private const string Path = "/api/v1/admin/subject-type-aliases";

    [Fact]
    public async Task an_alias_is_created_read_replaced_listed_and_deleted()
    {
        var caller = await fixture.SeedTenantAsync("alias-crud");
        using var client = fixture.Factory.CreateClient();

        using var created = await client.SendAsync(Admin(caller, HttpMethod.Post, Path, """{"alias":"  Crud Jurídica  ","type":"Company"}"""));
        var view = await created.Content.ReadFromJsonAsync<JsonElement>();
        var id = view.GetProperty("id").GetGuid();

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal($"{Path}/{id}", created.Headers.Location!.OriginalString);
        Assert.Equal("Crud Jurídica", view.GetProperty("alias").GetString());
        Assert.Equal("crudjuridica", view.GetProperty("normalizedAlias").GetString());
        Assert.Equal("Company", view.GetProperty("type").GetString());

        using var replaced = await client.SendAsync(Admin(caller, HttpMethod.Put, $"{Path}/{id}", """{"alias":"Crud Natural","type":"Person"}"""));
        var after = await replaced.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(HttpStatusCode.OK, replaced.StatusCode);
        Assert.Equal("crudnatural", after.GetProperty("normalizedAlias").GetString());
        Assert.Equal("Person", after.GetProperty("type").GetString());

        using var listed = await client.SendAsync(Admin(caller, HttpMethod.Get, $"{Path}?type=Person&size=100", null));
        var content = (await listed.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("content").EnumerateArray().ToList();
        Assert.Contains(content, item => item.GetProperty("id").GetGuid() == id);
        Assert.All(content, item => Assert.Equal("Person", item.GetProperty("type").GetString()));

        using var deleted = await client.SendAsync(Admin(caller, HttpMethod.Delete, $"{Path}/{id}", null));
        using var again = await client.SendAsync(Admin(caller, HttpMethod.Delete, $"{Path}/{id}", null));
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, again.StatusCode);
        Assert.Equal("SUBJECT_TYPE_ALIAS_NOT_FOUND", (await again.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
    }

    [Theory]
    [InlineData("""{"alias":"","type":"Company"}""")]
    [InlineData("""{"type":"Company"}""")]
    [InlineData("""{"alias":" - _ ","type":"Company"}""")]
    [InlineData("""{"alias":"COMPANY","type":"Person"}""")]
    [InlineData("""{"alias":"Per-son","type":"Person"}""")]
    [InlineData("""{"alias":"Sin tipo"}""")]
    public async Task an_invalid_alias_is_a_400_with_its_code(string body)
    {
        var caller = await fixture.SeedTenantAsync($"alias-bad-{Guid.NewGuid():N}"[..20]);
        using var client = fixture.Factory.CreateClient();

        using var response = await client.SendAsync(Admin(caller, HttpMethod.Post, Path, body));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("SUBJECT_TYPE_ALIAS_INVALID", (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
    }

    [Fact]
    public async Task an_alias_longer_than_100_characters_is_a_400()
    {
        var caller = await fixture.SeedTenantAsync("alias-long");
        using var client = fixture.Factory.CreateClient();

        using var response = await client.SendAsync(Admin(caller, HttpMethod.Post, Path, $$"""{"alias":"{{new string('a', 101)}}","type":"Company"}"""));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("SUBJECT_TYPE_ALIAS_INVALID", (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
    }

    [Fact]
    public async Task two_spellings_of_the_same_alias_are_a_409_that_names_the_existing_one_and_a_replace_may_keep_its_own()
    {
        var caller = await fixture.SeedTenantAsync("alias-dup");
        using var client = fixture.Factory.CreateClient();
        using var first = await client.SendAsync(Admin(caller, HttpMethod.Post, Path, """{"alias":"Dup Jurídica","type":"Company"}"""));
        var id = (await first.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        using var other = await client.SendAsync(Admin(caller, HttpMethod.Post, Path, """{"alias":"Dup Otra","type":"Person"}"""));
        var otherId = (await other.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        using var duplicate = await client.SendAsync(Admin(caller, HttpMethod.Post, Path, """{"alias":"DUP_JURIDICA","type":"Person"}"""));
        using var collides = await client.SendAsync(Admin(caller, HttpMethod.Put, $"{Path}/{otherId}", """{"alias":"dup-juridica","type":"Person"}"""));
        using var self = await client.SendAsync(Admin(caller, HttpMethod.Put, $"{Path}/{id}", """{"alias":"DUP JURIDICA","type":"Company"}"""));

        var problem = await duplicate.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        Assert.Equal("SUBJECT_TYPE_ALIAS_EXISTS", problem.GetProperty("code").GetString());
        Assert.Contains("Dup Jurídica", problem.GetProperty("detail").GetString(), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.Conflict, collides.StatusCode);
        Assert.Equal(HttpStatusCode.OK, self.StatusCode);
        using var cleanup1 = await client.SendAsync(Admin(caller, HttpMethod.Delete, $"{Path}/{id}", null));
        using var cleanup2 = await client.SendAsync(Admin(caller, HttpMethod.Delete, $"{Path}/{otherId}", null));
    }

    [Fact]
    public async Task replacing_an_unknown_alias_is_a_404()
    {
        var caller = await fixture.SeedTenantAsync("alias-404");
        using var client = fixture.Factory.CreateClient();

        using var response = await client.SendAsync(Admin(caller, HttpMethod.Put, $"{Path}/{Guid.NewGuid()}", """{"alias":"Nada","type":"Company"}"""));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task a_caller_without_tenants_manage_is_forbidden()
    {
        var caller = await fixture.SeedTenantAsync("alias-403");
        using var client = fixture.Factory.CreateClient();
        var request = Admin(caller, HttpMethod.Get, Path, null);
        request.Headers.Remove("X-Radar-Roles");
        request.Headers.Add("X-Radar-Roles", "Screenings.Read");

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task a_screening_and_a_supplier_accept_an_alias_and_store_and_return_the_canonical_type()
    {
        var caller = await fixture.SeedTenantAsync("alias-e2e");
        using var client = fixture.Factory.CreateClient();
        using var created = await client.SendAsync(Admin(caller, HttpMethod.Post, Path, """{"alias":"E2E Persona Jurídica","type":"Company"}"""));
        var aliasId = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        try
        {
            using var screening = await client.SendAsync(Screenings.Create(caller.Application, caller.Tenant, "Alias Subject SA", "alias-1", type: "e2e persona-juridica"));
            var screeningBody = await screening.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(HttpStatusCode.Created, screening.StatusCode);
            var storedScreening = await fixture.ScalarAsync<string>(
                "SELECT sb.subject_type FROM radar.screening_subjects ss JOIN radar.subjects sb ON sb.id = ss.subject_id WHERE ss.screening_request_id = @id",
                ("@id", screeningBody.GetProperty("id").GetGuid()));
            Assert.Equal("Company", storedScreening);

            using var supplier = await client.SendAsync(SupplierRequests.Json(
                HttpMethod.Post, caller.Application, caller.Tenant, "/api/v1/suppliers", new { name = "Alias SAC", type = "E2E Persona Jurídica", country = "PE", taxId = "20100070970" }));
            var supplierBody = await supplier.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(HttpStatusCode.Created, supplier.StatusCode);
            Assert.Equal("Company", supplierBody.GetProperty("type").GetString());
            var storedSupplier = await fixture.ScalarAsync<string>(
                "SELECT supplier_type FROM radar.suppliers WHERE id = @id",
                ("@id", supplierBody.GetProperty("id").GetGuid()));
            Assert.Equal("Company", storedSupplier);
        }
        finally
        {
            using var removed = await client.SendAsync(Admin(caller, HttpMethod.Delete, $"{Path}/{aliasId}", null));
        }
    }

    [Fact]
    public async Task an_unknown_or_deleted_alias_is_a_400_that_says_what_is_accepted()
    {
        var caller = await fixture.SeedTenantAsync("alias-unknown");
        using var client = fixture.Factory.CreateClient();
        using var created = await client.SendAsync(Admin(caller, HttpMethod.Post, Path, """{"alias":"Gone Natural","type":"Person"}"""));
        var aliasId = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        using var deleted = await client.SendAsync(Admin(caller, HttpMethod.Delete, $"{Path}/{aliasId}", null));

        using var unknown = await client.SendAsync(Screenings.Create(caller.Application, caller.Tenant, "Unknown Subject SA", "alias-2", type: "Animal"));
        using var gone = await client.SendAsync(Screenings.Create(caller.Application, caller.Tenant, "Gone Subject SA", "alias-3", type: "Gone Natural"));

        foreach (var response in new[] { unknown, gone })
        {
            var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Contains("configured aliases", problem.GetProperty("errors").GetProperty("subject.type")[0].GetString(), StringComparison.Ordinal);
        }
    }

    private static HttpRequestMessage Admin((string Application, string Tenant) caller, HttpMethod method, string path, string? body)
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
