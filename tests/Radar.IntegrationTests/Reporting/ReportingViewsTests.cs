using Radar.IntegrationTests.Infrastructure;

namespace Radar.IntegrationTests.Reporting;

/// <summary>What the reporting views return for a seeded tenant: minimisation, requester, source results, findings, coverage and tenant users.</summary>
[Collection(RadarCollection.Name)]
public sealed class ReportingViewsTests(RadarFixture fixture)
{
    private Task<List<object?[]>> QueryAsync(string sql, Guid tenantId) =>
        ReportingDb.QueryAsync(fixture.ConnectionString, sql, ("@t", tenantId));

    [Fact]
    public async Task a_person_supplier_has_no_name_and_a_company_shows_its_name()
    {
        var data = await ReportingSeed.SeedAsync(fixture, "rep-min");

        var rows = await QueryAsync("SELECT supplier_id, display_name, supplier_type, sector, last_risk_level FROM reporting.v1_dim_supplier WHERE tenant_id = @t", data.TenantId);

        Assert.Equal(3, rows.Count);
        Assert.Null(rows.Single(row => (Guid)row[0]! == data.Person)[1]);
        Assert.Equal("Acme Mining SAC", rows.Single(row => (Guid)row[0]! == data.Company)[1]);
        Assert.Equal("Mining", rows.Single(row => (Guid)row[0]! == data.Company)[3]);
    }

    [Fact]
    public async Task the_requester_is_a_user_a_monitoring_or_an_integration()
    {
        var data = await ReportingSeed.SeedAsync(fixture, "rep-req");

        var rows = await QueryAsync("SELECT screening_id, supplier_id, requester_type, requester_user_id, requester_application_id, origin FROM reporting.v1_fact_screenings WHERE tenant_id = @t", data.TenantId);
        var byId = rows.ToDictionary(row => (Guid)row[0]!);

        Assert.Equal(4, rows.Count);
        var user = byId[data.UserScreening];
        Assert.Equal(("User", data.SearcherId, null, data.Company), ((string)user[2]!, (Guid)user[3]!, user[4], (Guid)user[1]!));
        var monitoring = byId[data.MonitoringScreening];
        Assert.Equal(("Monitoring", null, null, "Automatic"), ((string)monitoring[2]!, monitoring[3], monitoring[4], (string)monitoring[5]!));
        var integration = byId[data.IntegrationScreening];
        Assert.Equal(("Integration", null, data.ApplicationId, data.Person), ((string)integration[2]!, integration[3], (Guid)integration[4]!, (Guid)integration[1]!));
        Assert.Null(byId[data.LooseScreening][1]);
    }

    [Fact]
    public async Task source_results_and_findings_are_counts_and_categories_per_screening()
    {
        var data = await ReportingSeed.SeedAsync(fixture, "rep-res");

        var results = await QueryAsync("SELECT screening_id, supplier_id, has_matches, match_count FROM reporting.v1_fact_source_results WHERE tenant_id = @t", data.TenantId);
        var findings = await QueryAsync("SELECT screening_id, supplier_id, risk_category, severity FROM reporting.v1_fact_findings WHERE tenant_id = @t ORDER BY severity", data.TenantId);

        Assert.Equal(2, results.Count);
        Assert.Equal((true, 2, data.Company), results.Select(row => ((bool)row[2]!, (int)row[3]!, (Guid)row[1]!)).Single(row => row.Item1));
        Assert.Equal(2, findings.Count);
        Assert.All(findings, row => Assert.Equal((data.UserScreening, data.Company, "sanctions"), ((Guid)row[0]!, (Guid)row[1]!, (string)row[2]!)));
        Assert.Equal(["High", "Medium"], findings.Select(row => (string)row[3]!));
    }

    [Fact]
    public async Task the_coverage_of_a_run_has_screened_covered_and_over_limit_rows()
    {
        var data = await ReportingSeed.SeedAsync(fixture, "rep-cov");

        var rows = await QueryAsync("SELECT supplier_id, outcome, screening_id, previous_risk_level, risk_level, covered_by_run_id FROM reporting.v1_fact_monitoring_coverage WHERE tenant_id = @t AND run_id = @r ORDER BY outcome", data.TenantId, data.Run);

        Assert.Equal(["Changed", "Covered", "OverLimit"], rows.Select(row => (string)row[1]!));
        Assert.Equal((data.Company, data.MonitoringScreening, "Low", "High", null), ((Guid)rows[0][0]!, (Guid)rows[0][2]!, (string)rows[0][3]!, (string)rows[0][4]!, rows[0][5]));
        Assert.Equal((data.Person, data.FirstRun), ((Guid)rows[1][0]!, (Guid)rows[1][5]!));
        Assert.Equal((data.CompanyCut, null), ((Guid)rows[2][0]!, rows[2][5]));
    }

    [Fact]
    public async Task a_run_exposes_the_frequency_it_ran_with()
    {
        var data = await ReportingSeed.SeedAsync(fixture, "rep-run");

        var rows = await QueryAsync("SELECT run_id, schedule_frequency, suppliers_total FROM reporting.v1_fact_monitoring_runs WHERE tenant_id = @t", data.TenantId);

        Assert.Equal(2, rows.Count);
        Assert.Equal("Weekly", rows.Single(row => (Guid)row[0]! == data.Run)[1]);
    }

    [Fact]
    public async Task the_windows_are_executed_with_their_delay_or_missed()
    {
        var data = await ReportingSeed.SeedAsync(fixture, "rep-win");

        var rows = await QueryAsync("SELECT status, run_id, delay_seconds FROM reporting.v1_fact_monitoring_windows WHERE tenant_id = @t ORDER BY status", data.TenantId);

        Assert.Equal(2, rows.Count);
        Assert.Equal(("Executed", data.Run), ((string)rows[0][0]!, (Guid)rows[0][1]!));
        Assert.InRange((long)rows[0][2]!, 90, 120);
        Assert.Equal(("Missed", null, null), ((string)rows[1][0]!, rows[1][1], rows[1][2]));
    }

    [Fact]
    public async Task tenant_users_are_the_linked_and_the_searchers_of_that_tenant_only()
    {
        var a = await ReportingSeed.SeedAsync(fixture, "rep-usr-a");
        var b = await ReportingSeed.SeedAsync(fixture, "rep-usr-b");

        var users = (await QueryAsync("SELECT user_id FROM reporting.v1_dim_tenant_user WHERE tenant_id = @t", a.TenantId)).Select(row => (Guid)row[0]!).Order().ToList();

        Assert.Equal(new[] { a.LinkedUserId, a.SearcherId }.Order(), users);
        Assert.DoesNotContain(b.LinkedUserId, users);
        Assert.DoesNotContain(b.SearcherId, users);
    }

    [Fact]
    public async Task applications_are_listed_per_tenant()
    {
        var data = await ReportingSeed.SeedAsync(fixture, "rep-app");

        var rows = await QueryAsync("SELECT application_id, name FROM reporting.v1_dim_application WHERE tenant_id = @t", data.TenantId);

        Assert.Equal([(data.ApplicationId, data.Application)], rows.Select(row => ((Guid)row[0]!, (string)row[1]!)));
    }

    private Task<List<object?[]>> QueryAsync(string sql, Guid tenantId, Guid runId) =>
        ReportingDb.QueryAsync(fixture.ConnectionString, sql, ("@t", tenantId), ("@r", runId));
}
