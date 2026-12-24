using Radar.IntegrationTests.Infrastructure;

namespace Radar.IntegrationTests.Reporting;

/// <summary>The reporting.v1_* views are a public contract: any change to their columns must be deliberate (a new version, not an edit).</summary>
[Collection(RadarCollection.Name)]
public sealed class ReportingContractTests(RadarFixture fixture)
{
    private static readonly Dictionary<string, string> Expected = new()
    {
        ["v1_dim_application"] = "tenant_id,application_id,name",
        ["v1_dim_schedule"] = "tenant_id,schedule_id,name,frequency,is_enabled,is_default,deleted_at,next_run_at,created_at",
        ["v1_dim_source"] = "source_id,code,name,category,country",
        ["v1_dim_supplier"] = "tenant_id,supplier_id,display_name,supplier_type,third_party_type,sector,country,status,last_risk_level,last_screening_status,last_screened_at,last_match_count,created_at",
        ["v1_dim_tenant"] = "tenant_id,code,name",
        ["v1_dim_tenant_user"] = "tenant_id,user_id,display_name,role,is_active",
        ["v1_fact_findings"] = "tenant_id,finding_id,screening_id,supplier_id,source_id,finding_type,risk_category,severity,retrieved_at",
        ["v1_fact_monitoring_coverage"] = "tenant_id,run_id,supplier_id,outcome,screening_id,previous_risk_level,risk_level,covered_by_run_id",
        ["v1_fact_monitoring_runs"] = "tenant_id,run_id,schedule_id,run_trigger,status,schedule_frequency,scheduled_for,started_at,completed_at,suppliers_total,suppliers_new_findings,suppliers_changed,suppliers_unchanged,suppliers_baseline,suppliers_failed",
        ["v1_fact_monitoring_windows"] = "tenant_id,schedule_id,due_at,frequency,status,run_id,delay_seconds",
        ["v1_fact_screenings"] = "tenant_id,screening_id,supplier_id,origin,requester_type,requester_user_id,requester_application_id,status,requested_at,completed_at",
        ["v1_fact_source_results"] = "tenant_id,screening_id,supplier_id,source_id,has_matches,match_count,retrieved_at",
    };

    private async Task<Dictionary<string, string>> ActualAsync()
    {
        var rows = await ReportingDb.QueryAsync(
            fixture.ConnectionString,
            "SELECT TABLE_NAME, COLUMN_NAME FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = N'reporting' ORDER BY TABLE_NAME, ORDINAL_POSITION");
        return rows.GroupBy(row => (string)row[0]!).ToDictionary(group => group.Key, group => string.Join(',', group.Select(row => (string)row[1]!)));
    }

    [Fact]
    public async Task the_views_and_their_columns_are_exactly_the_documented_v1_contract()
    {
        var actual = await ActualAsync();

        Assert.Equal(Expected.OrderBy(pair => pair.Key, StringComparer.Ordinal), actual.OrderBy(pair => pair.Key, StringComparer.Ordinal));
    }

    [Fact]
    public async Task no_view_exposes_an_email_a_document_a_matched_name_a_description_or_a_payload()
    {
        var actual = await ActualAsync();
        string[] forbidden = ["email", "tax_id", "document", "matched_name", "full_name", "supplier_name", "description", "payload", "summary", "url", "entra"];

        var offending = actual.SelectMany(view => view.Value.Split(',').Where(column => forbidden.Any(column.Contains)).Select(column => $"{view.Key}.{column}")).ToList();

        Assert.Empty(offending);
        Assert.NotEmpty(actual);
    }
}
