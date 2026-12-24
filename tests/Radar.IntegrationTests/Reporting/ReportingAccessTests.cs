using Microsoft.Data.SqlClient;
using Radar.IntegrationTests.Infrastructure;

namespace Radar.IntegrationTests.Reporting;

/// <summary>The role radar_reporting_reader reads the reporting views and nothing else.</summary>
[Collection(RadarCollection.Name)]
public sealed class ReportingAccessTests(RadarFixture fixture)
{
    [Fact]
    public async Task the_schema_reporting_has_the_owner_of_the_schema_radar()
    {
        var owners = await ReportingDb.QueryAsync(fixture.ConnectionString, "SELECT (SELECT principal_id FROM sys.schemas WHERE name = N'reporting'), (SELECT principal_id FROM sys.schemas WHERE name = N'radar')");

        Assert.NotNull(owners.Single()[0]);
        Assert.Equal(owners.Single()[1], owners.Single()[0]);
    }

    [Fact]
    public async Task running_the_script_again_succeeds_and_keeps_the_grant()
    {
        var script = ReportingScript.Read();
        await using var connection = new SqlConnection(fixture.ConnectionString);
        await connection.OpenAsync();

        foreach (var batch in System.Text.RegularExpressions.Regex.Split(script, @"^GO\s*$", System.Text.RegularExpressions.RegexOptions.Multiline).Where(batch => !string.IsNullOrWhiteSpace(batch)))
        {
            await ReportingDb.ReadAsync(connection, batch);
        }

        var views = await ReportingDb.ReadAsync(connection, "SELECT COUNT(*) FROM INFORMATION_SCHEMA.VIEWS WHERE TABLE_SCHEMA = N'reporting'");
        var granted = await ReportingDb.ReadAsync(connection, "SELECT COUNT(*) FROM sys.database_permissions WHERE class_desc = N'SCHEMA' AND permission_name = N'SELECT' AND grantee_principal_id = DATABASE_PRINCIPAL_ID(N'radar_reporting_reader')");
        Assert.Equal(12, views.Single()[0]);
        Assert.Equal(1, granted.Single()[0]);
    }

    [Fact]
    public async Task a_member_of_the_reader_role_reads_the_views_but_not_the_tables()
    {
        const string Member = "reporting_probe";
        await using var connection = new SqlConnection(fixture.ConnectionString);
        await connection.OpenAsync();
        await ReportingDb.ReadAsync(connection, $"CREATE USER {Member} WITHOUT LOGIN; ALTER ROLE radar_reporting_reader ADD MEMBER {Member};");
        try
        {
            await ReportingDb.ReadAsync(connection, $"EXECUTE AS USER = N'{Member}'");
            try
            {
                var tenants = await ReportingDb.ReadAsync(connection, "SELECT COUNT(*) FROM reporting.v1_dim_tenant");
                var denied = await Assert.ThrowsAsync<SqlException>(() => ReportingDb.ReadAsync(connection, "SELECT COUNT(*) FROM radar.tenants"));

                Assert.NotNull(tenants.Single()[0]);
                Assert.Equal(229, denied.Number);
            }
            finally
            {
                await ReportingDb.ReadAsync(connection, "REVERT");
            }
        }
        finally
        {
            await ReportingDb.ReadAsync(connection, $"DROP USER {Member}");
        }
    }
}
