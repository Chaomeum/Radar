using System.Net;
using Radar.IntegrationTests.Infrastructure;

namespace Radar.IntegrationTests;

/// <summary>The API boots against a real SQL Server and the migrations of the schema <c>radar</c> are applied.</summary>
[Collection(RadarCollection.Name)]
public sealed class MigrationSmokeTests(RadarFixture fixture)
{
    [Fact]
    public async Task the_api_starts_and_the_migrations_create_the_schema_and_the_catalog()
    {
        var tables = await fixture.ScalarAsync<int>("SELECT COUNT(*) FROM sys.tables WHERE SCHEMA_NAME(schema_id) = 'radar'");
        var sources = await fixture.ScalarAsync<int>("SELECT COUNT(*) FROM radar.sources");

        Assert.True(tables > 10, $"Expected the radar tables, found {tables}.");
        Assert.True(sources > 0);
    }

    [Fact]
    public async Task interpol_is_inactive_and_cannot_be_selected_until_the_python_worker_is_deployed()
    {
        var active = await fixture.ScalarAsync<int>("SELECT COUNT(*) FROM radar.sources WHERE code = N'INTERPOL' AND is_active = 1");
        var python = await fixture.ScalarAsync<int>("SELECT COUNT(*) FROM radar.sources WHERE execution_profile = N'Python' AND is_active = 1");

        Assert.Equal(0, active);
        Assert.Equal(0, python);
    }

    [Fact]
    public async Task adverse_media_searches_the_last_year_in_date_windows_by_default()
    {
        var lookback = await fixture.ScalarAsync<string>("SELECT JSON_VALUE(settings, '$.lookbackDays') FROM radar.sources WHERE code = N'AM'");
        var window = await fixture.ScalarAsync<string>("SELECT JSON_VALUE(settings, '$.googleWindowDays') FROM radar.sources WHERE code = N'AM'");

        Assert.Equal("365", lookback);
        Assert.Equal("92", window);
    }

    [Fact]
    public async Task an_application_that_is_not_registered_is_rejected_with_forbidden()
    {
        using var client = fixture.Factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/screenings");
        request.Headers.Add("X-Radar-Application", "nobody");

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }
}
