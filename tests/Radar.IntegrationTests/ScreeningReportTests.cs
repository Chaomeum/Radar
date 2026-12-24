using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Radar.IntegrationTests.Infrastructure;

namespace Radar.IntegrationTests;

/// <summary>GET /screenings/{id}/report.pdf: a PDF once finished, 409 before, 404 for another tenant.</summary>
[Collection(RadarCollection.Name)]
public sealed class ScreeningReportTests(RadarFixture fixture)
{
    [Fact]
    public async Task the_report_is_a_pdf_when_the_screening_finished_and_409_before()
    {
        var tenant = await fixture.SeedTenantAsync("rep-a");
        using var client = fixture.Factory.CreateClient();
        using var created = await client.SendAsync(Screenings.Create(tenant.Application, tenant.Tenant, "Reporte Alfa SA", "rep-1"));
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        using var early = await client.SendAsync(Screenings.Get(tenant.Application, tenant.Tenant, $"/api/v1/screenings/{id}/report.pdf"));
        Assert.Equal(HttpStatusCode.Conflict, early.StatusCode);

        await fixture.ScalarAsync<int>("UPDATE radar.screening_requests SET status = N'Completed', completed_at = SYSDATETIMEOFFSET() WHERE id = @id; SELECT 1;", ("@id", id));
        using var done = await client.SendAsync(Screenings.Get(tenant.Application, tenant.Tenant, $"/api/v1/screenings/{id}/report.pdf"));

        Assert.Equal(HttpStatusCode.OK, done.StatusCode);
        Assert.Equal("application/pdf", done.Content.Headers.ContentType?.MediaType);
        var bytes = await done.Content.ReadAsByteArrayAsync();
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(bytes, 0, 4));
    }

    [Fact]
    public async Task another_tenant_cannot_download_the_report()
    {
        var a = await fixture.SeedTenantAsync("rep-iso-a");
        var b = await fixture.SeedTenantAsync("rep-iso-b");
        using var client = fixture.Factory.CreateClient();
        using var created = await client.SendAsync(Screenings.Create(a.Application, a.Tenant, "Reporte Beta SA", "rep-2"));
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        await fixture.ScalarAsync<int>("UPDATE radar.screening_requests SET status = N'Completed', completed_at = SYSDATETIMEOFFSET() WHERE id = @id; SELECT 1;", ("@id", id));

        using var other = await client.SendAsync(Screenings.Get(b.Application, b.Tenant, $"/api/v1/screenings/{id}/report.pdf"));

        Assert.Equal(HttpStatusCode.NotFound, other.StatusCode);
    }
}
