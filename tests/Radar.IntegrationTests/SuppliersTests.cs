using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Radar.IntegrationTests.Infrastructure;
using Radar.TestSupport;

namespace Radar.IntegrationTests;

/// <summary>The portfolio of suppliers: import, upsert, isolation between clients and bulk screening.</summary>
[Collection(RadarCollection.Name)]
public sealed class SuppliersTests(RadarFixture fixture)
{
    [Fact]
    public async Task an_import_creates_reports_bad_rows_and_is_idempotent()
    {
        var a = await fixture.SeedTenantAsync("sup-imp");
        using var client = fixture.Factory.CreateClient();
        var file = XlsxBuilder.Suppliers(
            ["Acme SAC", "Company", "PE", "20100070970"],
            ["Juan Perez", "Person", "Spain", null],
            ["Broken", "Thing", "ZZ", null],
            ["Acme Again", "Company", "PE", "20100070970"]);

        using var first = await client.SendAsync(SupplierRequests.Import(a.Application, a.Tenant, file));
        var summary = await first.Content.ReadFromJsonAsync<JsonElement>();

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(4, summary.GetProperty("totalRows").GetInt32());
        Assert.Equal(2, summary.GetProperty("created").GetInt32());
        Assert.Equal(2, summary.GetProperty("errorCount").GetInt32());
        var errors = summary.GetProperty("errors").EnumerateArray().ToList();
        Assert.Contains(errors, error => error.GetProperty("row").GetInt32() == 4 && error.GetProperty("code").GetString() == "TYPE_INVALID");
        Assert.Contains(errors, error => error.GetProperty("row").GetInt32() == 5 && error.GetProperty("code").GetString() == "DUPLICATE_IN_FILE");

        using var second = await client.SendAsync(SupplierRequests.Import(a.Application, a.Tenant, file));
        var again = await second.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(0, again.GetProperty("created").GetInt32());
        Assert.Equal(2, again.GetProperty("skipped").GetInt32());

        using var list = await client.SendAsync(Screenings.Get(a.Application, a.Tenant, "/api/v1/suppliers"));
        Assert.Equal(2, (await list.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("content").GetArrayLength());
    }

    [Fact]
    public async Task a_client_does_not_see_the_suppliers_of_another_client()
    {
        var a = await fixture.SeedTenantAsync("sup-iso-a");
        var b = await fixture.SeedTenantAsync("sup-iso-b");
        using var client = fixture.Factory.CreateClient();
        using var imported = await client.SendAsync(SupplierRequests.Import(a.Application, a.Tenant, XlsxBuilder.Suppliers(["Isolated SAC", "Company", "PE", "20555555551"])));
        using var created = await client.SendAsync(SupplierRequests.Json(HttpMethod.Post, a.Application, a.Tenant, "/api/v1/suppliers", new { name = "Own SAC", type = "Company", country = "PE", taxId = "20555555552" }));
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        using var otherList = await client.SendAsync(Screenings.Get(b.Application, b.Tenant, "/api/v1/suppliers"));
        using var otherRead = await client.SendAsync(Screenings.Get(b.Application, b.Tenant, $"/api/v1/suppliers/{id}"));
        using var otherScreen = await client.SendAsync(SupplierRequests.Json(HttpMethod.Post, b.Application, b.Tenant, "/api/v1/suppliers/screenings", new { supplierIds = new[] { id } }));
        using var sameInOther = await client.SendAsync(SupplierRequests.Json(HttpMethod.Post, b.Application, b.Tenant, "/api/v1/suppliers", new { name = "Own SAC", type = "Company", country = "PE", taxId = "20555555552" }));

        Assert.DoesNotContain("Isolated SAC", await otherList.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.NotFound, otherRead.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, otherScreen.StatusCode);
        Assert.Equal(HttpStatusCode.Created, sameInOther.StatusCode);
    }

    [Fact]
    public async Task a_supplier_can_be_created_once_updated_and_archived()
    {
        var a = await fixture.SeedTenantAsync("sup-crud");
        using var client = fixture.Factory.CreateClient();
        var body = new { name = "Crud SAC", type = "Company", country = "Peru", taxId = "20100070970" };

        using var created = await client.SendAsync(SupplierRequests.Json(HttpMethod.Post, a.Application, a.Tenant, "/api/v1/suppliers", body));
        using var duplicate = await client.SendAsync(SupplierRequests.Json(HttpMethod.Post, a.Application, a.Tenant, "/api/v1/suppliers", body));
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        using var updated = await client.SendAsync(SupplierRequests.Json(HttpMethod.Put, a.Application, a.Tenant, $"/api/v1/suppliers/{id}", new { name = "Crud Renamed SAC", type = "Company", country = "PE", taxId = "20100070970" }));
        using var archived = await client.SendAsync(SupplierRequests.Json(HttpMethod.Post, a.Application, a.Tenant, $"/api/v1/suppliers/{id}/archive", new { }));

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        Assert.Equal("Crud Renamed SAC", (await updated.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("name").GetString());
        Assert.Equal("Archived", (await archived.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("status").GetString());
    }

    [Fact]
    public async Task a_bad_file_is_rejected_as_a_whole()
    {
        var a = await fixture.SeedTenantAsync("sup-bad");
        using var client = fixture.Factory.CreateClient();

        using var wrongHeader = await client.SendAsync(SupplierRequests.Import(a.Application, a.Tenant, XlsxBuilder.Build([["a", "b"], ["1", "2"]])));
        using var notExcel = await client.SendAsync(SupplierRequests.Import(a.Application, a.Tenant, "x,y"u8.ToArray()));
        using var wrongType = await client.SendAsync(SupplierRequests.Import(a.Application, a.Tenant, XlsxBuilder.Suppliers(), contentType: "text/csv"));

        Assert.Equal(HttpStatusCode.BadRequest, wrongHeader.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, notExcel.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, wrongType.StatusCode);
        Assert.Contains("SUPPLIER_IMPORT_INVALID", await wrongHeader.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task screening_suppliers_creates_screenings_and_remembers_the_latest()
    {
        var a = await fixture.SeedTenantAsync("sup-scr");
        using var client = fixture.Factory.CreateClient();
        using var imported = await client.SendAsync(SupplierRequests.Import(a.Application, a.Tenant, XlsxBuilder.Suppliers(["Screened One SAC", "Company", "PE", "20100070971"], ["Screened Two SAC", "Company", "PE", "20100070972"])));

        using var response = await client.SendAsync(SupplierRequests.Json(HttpMethod.Post, a.Application, a.Tenant, "/api/v1/suppliers/screenings", new { all = true }, "bulk-1"));
        var result = await response.Content.ReadFromJsonAsync<JsonElement>();
        using var replay = await client.SendAsync(SupplierRequests.Json(HttpMethod.Post, a.Application, a.Tenant, "/api/v1/suppliers/screenings", new { all = true }, "bulk-1"));
        var replayed = await replay.Content.ReadFromJsonAsync<JsonElement>();
        using var neither = await client.SendAsync(SupplierRequests.Json(HttpMethod.Post, a.Application, a.Tenant, "/api/v1/suppliers/screenings", new { }));
        using var list = await client.SendAsync(Screenings.Get(a.Application, a.Tenant, "/api/v1/suppliers"));

        Assert.Equal(2, result.GetProperty("created").GetInt32());
        Assert.Equal(result.GetProperty("screenings")[0].GetProperty("screeningId").GetGuid(), replayed.GetProperty("screenings")[0].GetProperty("screeningId").GetGuid());
        Assert.Equal(HttpStatusCode.BadRequest, neither.StatusCode);
        var content = (await list.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("content");
        Assert.All(content.EnumerateArray(), supplier => Assert.NotEqual(JsonValueKind.Null, supplier.GetProperty("lastResult").ValueKind));
    }

    [Fact]
    public async Task a_supplier_batch_queues_bulk_searches_and_a_single_screening_an_interactive_one_with_their_tenant()
    {
        var a = await fixture.SeedTenantAsync("sup-class");
        using var client = fixture.Factory.CreateClient();
        using var created = await client.SendAsync(SupplierRequests.Json(HttpMethod.Post, a.Application, a.Tenant, "/api/v1/suppliers", new { name = "Bulk Class SAC", type = "Company", country = "PE", taxId = "20555555561" }));
        var supplierId = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        using var batch = await client.SendAsync(SupplierRequests.Json(HttpMethod.Post, a.Application, a.Tenant, "/api/v1/suppliers/screenings", new { supplierIds = new[] { supplierId } }));
        var bulkId = (await batch.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("screenings")[0].GetProperty("screeningId").GetGuid();
        using var single = await client.SendAsync(Screenings.Create(a.Application, a.Tenant, "Single Class SAC", "sup-class-1"));
        var singleId = (await single.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        Assert.Equal(HttpStatusCode.Created, single.StatusCode);
        Assert.Equal(1, await QueuedAsync(bulkId, priority: 1));
        Assert.Equal(1, await QueuedAsync(singleId, priority: 0));
    }

    /// <summary>The outbox messages of a screening with the given class and the tenant of the screening.</summary>
    private Task<int> QueuedAsync(Guid screeningId, byte priority) => fixture.ScalarAsync<int>(
        """
        SELECT COUNT(*) FROM radar.outbox_messages AS o
        JOIN radar.source_searches AS s ON s.id = o.source_search_id
        JOIN radar.screening_requests AS r ON r.id = s.screening_request_id
        WHERE r.id = @screeningId AND o.priority = @priority AND o.tenant_id = r.tenant_id
        """,
        ("@screeningId", screeningId),
        ("@priority", priority));

    [Fact]
    public async Task the_inventory_is_filtered_exported_and_has_the_history_of_searches()
    {
        var a = await fixture.SeedTenantAsync("sup-inv");
        var b = await fixture.SeedTenantAsync("sup-inv-b");
        using var client = fixture.Factory.CreateClient();
        using var one = await client.SendAsync(SupplierRequests.Json(HttpMethod.Post, a.Application, a.Tenant, "/api/v1/suppliers", new { name = "Inventory One SAC", type = "Company", country = "PE", taxId = "20100070981", tradeName = "Uno", documentType = "RUC", thirdPartyType = "Customer", sector = "Mining" }));
        using var two = await client.SendAsync(SupplierRequests.Json(HttpMethod.Post, a.Application, a.Tenant, "/api/v1/suppliers", new { name = "Inventory Two SAC", type = "Company", country = "CO", taxId = "9001234561", documentType = "NIT" }));
        using var bad = await client.SendAsync(SupplierRequests.Json(HttpMethod.Post, a.Application, a.Tenant, "/api/v1/suppliers", new { name = "Inventory Bad SAC", type = "Company", country = "PE", sector = "Nope" }));
        var id = (await one.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        using var screened = await client.SendAsync(SupplierRequests.Json(HttpMethod.Post, a.Application, a.Tenant, "/api/v1/suppliers/screenings", new { supplierIds = new[] { id } }));

        using var byType = await client.SendAsync(Screenings.Get(a.Application, a.Tenant, "/api/v1/suppliers?thirdPartyType=Customer&sector=Mining&documentType=RUC&country=PE"));
        using var byOther = await client.SendAsync(Screenings.Get(a.Application, a.Tenant, "/api/v1/suppliers?documentType=NIT"));
        using var export = await client.SendAsync(Screenings.Get(a.Application, a.Tenant, "/api/v1/suppliers/export.xlsx?country=PE"));
        using var history = await client.SendAsync(Screenings.Get(a.Application, a.Tenant, $"/api/v1/suppliers/{id}/screenings"));
        using var foreignHistory = await client.SendAsync(Screenings.Get(b.Application, b.Tenant, $"/api/v1/suppliers/{id}/screenings"));

        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        var filtered = (await byType.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("content");
        Assert.Equal("Inventory One SAC", Assert.Single(filtered.EnumerateArray()).GetProperty("name").GetString());
        Assert.Equal("Inventory Two SAC", Assert.Single((await byOther.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("content").EnumerateArray()).GetProperty("name").GetString());
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", export.Content.Headers.ContentType?.MediaType);
        Assert.True((await export.Content.ReadAsByteArrayAsync()).Length > 0);
        Assert.Equal(1, (await history.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("page").GetProperty("totalElements").GetInt32());
        Assert.Equal(HttpStatusCode.NotFound, foreignHistory.StatusCode);
    }

    [Fact]
    public async Task the_template_is_an_xlsx_download()
    {
        var a = await fixture.SeedTenantAsync("sup-tpl");
        using var client = fixture.Factory.CreateClient();

        using var response = await client.SendAsync(Screenings.Get(a.Application, a.Tenant, "/api/v1/suppliers/template"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", response.Content.Headers.ContentType?.MediaType);
    }
}
