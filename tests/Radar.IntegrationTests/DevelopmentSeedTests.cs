using Microsoft.AspNetCore.Builder;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Hosting;
using Radar.Api.Infrastructure.Persistence;
using Radar.IntegrationTests.Infrastructure;

namespace Radar.IntegrationTests;

/// <summary>The demo clients and <c>radar-dev-local</c> exist only in Development, and the migration retires them from deployed environments (audit SEC-014).</summary>
[Collection(RadarCollection.Name)]
public sealed class DevelopmentSeedTests(RadarFixture fixture)
{
    private const string DevApplication = "a0000000-0000-4000-8000-000000000001";
    private const string DemoRows = """
        SELECT (SELECT COUNT(*) FROM radar.applications WHERE code = N'radar-dev-local')
             + (SELECT COUNT(*) FROM radar.tenants WHERE code IN (N'demo-a', N'demo-b'))
        """;

    [Fact]
    public async Task development_has_the_demo_tenants_and_the_dev_application_with_their_sources()
    {
        Assert.Equal(3, await fixture.ScalarAsync<int>(DemoRows));
        Assert.Equal(2, await fixture.ScalarAsync<int>($"SELECT COUNT(*) FROM radar.application_tenants WHERE application_id = '{DevApplication}'"));
        Assert.Equal(7, await fixture.ScalarAsync<int>($"SELECT COUNT(*) FROM radar.tenant_sources WHERE application_id = '{DevApplication}'"));
    }

    [Fact]
    public async Task outside_development_the_startup_does_not_seed()
    {
        // No database is registered: the gate must return before it resolves the context.
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = Environments.Staging });
        await using var app = builder.Build();

        await app.SeedDevelopmentDataAsync();
    }

    [Fact]
    public async Task the_migration_deletes_the_dev_rows_of_a_deployed_database()
    {
        var database = await DeployedDatabaseAsync();

        await database.RunMigrationAsync();

        Assert.Equal(0, await database.ScalarAsync(DemoRows));
        Assert.Equal(0, await database.ScalarAsync($"SELECT COUNT(*) FROM radar.tenant_sources WHERE application_id = '{DevApplication}'"));
    }

    [Fact]
    public async Task the_migration_deactivates_instead_of_deleting_dev_rows_that_have_screenings()
    {
        var database = await DeployedDatabaseAsync();
        await database.ExecuteAsync($"""
            INSERT INTO radar.screening_requests (id, tenant_id, application_id, request_hash, status, requested_at)
            VALUES (NEWID(), '7e000000-0000-4000-8000-000000000001', '{DevApplication}', REPLICATE('a', 64), N'Completed', SYSDATETIMEOFFSET())
            """);

        await database.RunMigrationAsync();

        Assert.Equal(1, await database.ScalarAsync("SELECT COUNT(*) FROM radar.applications WHERE code = N'radar-dev-local' AND is_active = 0"));
        Assert.Equal(1, await database.ScalarAsync("SELECT COUNT(*) FROM radar.tenants WHERE code = N'demo-a' AND is_active = 0"));
        Assert.Equal(0, await database.ScalarAsync("SELECT COUNT(*) FROM radar.tenants WHERE code = N'demo-b'"));
        Assert.Equal(1, await database.ScalarAsync("SELECT COUNT(*) FROM radar.screening_requests"));
        Assert.Equal(0, await database.ScalarAsync("SELECT COUNT(*) FROM radar.application_tenants"));
    }

    // A fresh database migrated and seeded by a Development host: the state a deployed database had before this change.
    private async Task<ScratchDatabase> DeployedDatabaseAsync()
    {
        var name = $"radar_seed_{Guid.NewGuid():N}";
        var connectionString = new SqlConnectionStringBuilder(fixture.ConnectionString) { InitialCatalog = name }.ConnectionString;
        await using (var master = new SqlConnection(fixture.ConnectionString))
        {
            await master.OpenAsync();
            await using var create = master.CreateCommand();
            create.CommandText = $"CREATE DATABASE [{name}]";
            await create.ExecuteNonQueryAsync();
        }

        await using var factory = new RadarApiFactory(connectionString);
        factory.CreateClient().Dispose();
        return new ScratchDatabase(connectionString);
    }

    private sealed class ScratchDatabase(string connectionString)
    {
        public async Task RunMigrationAsync()
        {
            var assembly = typeof(Program).Assembly;
            var resource = assembly.GetManifestResourceNames().Single(name => name.EndsWith("__remove_development_seeds.sql", StringComparison.Ordinal));
            using var reader = new StreamReader(assembly.GetManifestResourceStream(resource)!);
            // The seed now also holds the dev personas, which the historical migration never knew about.
            await ExecuteAsync("DELETE FROM radar.portal_user_tenants; DELETE FROM radar.users WHERE email LIKE N'%@radar.local';");
            await ExecuteAsync(await reader.ReadToEndAsync());
        }

        public async Task ExecuteAsync(string sql)
        {
            await using var connection = new SqlConnection(connectionString);
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = sql;
            await command.ExecuteNonQueryAsync();
        }

        public async Task<int> ScalarAsync(string sql)
        {
            await using var connection = new SqlConnection(connectionString);
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = sql;
            return (int)(await command.ExecuteScalarAsync())!;
        }
    }
}
