using Radar.IntegrationTests.Infrastructure;
using Radar.IntegrationTests.Monitoring;

namespace Radar.IntegrationTests.Reporting;

/// <summary>Seeds, with raw SQL, a tenant with suppliers, screenings of every kind of requester, results, findings and a monitoring run.</summary>
public static class ReportingSeed
{
    /// <summary>Creates the tenant and its data; the suffix makes the codes unique.</summary>
    public static async Task<ReportingData> SeedAsync(RadarFixture fixture, string suffix)
    {
        var (application, tenant) = await fixture.SeedTenantAsync(suffix);
        var tenantId = await MonitoringTestData.TenantIdAsync(fixture, tenant);
        var applicationId = await fixture.ScalarAsync<Guid>("SELECT id FROM radar.applications WHERE code = @c", ("@c", application));
        var data = new ReportingData
        {
            Application = application,
            ApplicationId = applicationId,
            TenantId = tenantId,
            LinkedUserEmail = $"linked-{suffix}@example.test",
            LinkedUserId = Guid.NewGuid(),
            SearcherEmail = $"searcher-{suffix}@example.test",
            SearcherId = Guid.NewGuid(),
            Company = Guid.NewGuid(),
            Person = Guid.NewGuid(),
            CompanyCut = Guid.NewGuid(),
            UserScreening = Guid.NewGuid(),
            IntegrationScreening = Guid.NewGuid(),
            MonitoringScreening = Guid.NewGuid(),
            LooseScreening = Guid.NewGuid(),
            FirstRun = Guid.NewGuid(),
            Run = Guid.NewGuid(),
        };

        await MonitoringTestData.ExecuteAsync(
            fixture,
            """
            DECLARE @now DATETIMEOFFSET = SYSDATETIMEOFFSET();

            INSERT INTO radar.users (id, email, display_name, role, is_active, created_at, updated_at) VALUES
                (@linkedId, @linkedEmail, N'Linked User', N'Client', 1, @now, @now),
                (@searcherId, @searcherEmail, N'Searcher User', N'Operator', 1, @now, @now);
            INSERT INTO radar.portal_user_tenants (user_id, tenant_id, linked_at) VALUES (@linkedId, @t, @now);

            INSERT INTO radar.suppliers (id, tenant_id, name, normalized_name, supplier_type, country, tax_id, supplier_key, status, last_screening_id, last_screening_status, last_risk_level, last_screened_at, last_match_count, third_party_type, sector, created_at, updated_at) VALUES
                (@company, @t, N'Acme Mining SAC', N'acme mining sac', N'Company', N'PE', N'20100000001', LOWER(CONVERT(CHAR(64), HASHBYTES('SHA2_256', 'c' + @sfx), 2)), N'Active', NULL, N'Completed', N'High', @now, 2, N'Supplier', N'Mining', @now, @now),
                (@person, @t, N'Jane Roe', N'jane roe', N'Person', N'PE', N'12345678', LOWER(CONVERT(CHAR(64), HASHBYTES('SHA2_256', 'p' + @sfx), 2)), N'Active', NULL, NULL, NULL, NULL, NULL, N'Supplier', N'Services', @now, @now),
                (@cut, @t, N'Beta Trading SAC', N'beta trading sac', N'Company', N'CO', N'20100000002', LOWER(CONVERT(CHAR(64), HASHBYTES('SHA2_256', 'x' + @sfx), 2)), N'Active', NULL, NULL, NULL, NULL, NULL, N'Supplier', N'Retail', @now, @now);

            INSERT INTO radar.subjects (id, tenant_id, subject_type, country, tax_id, full_name, normalized_name, subject_key, created_at) VALUES
                (@subjectCompany, @t, N'Company', N'PE', N'20100000001', N'Acme Mining SAC', N'acme mining sac', LOWER(CONVERT(CHAR(64), HASHBYTES('SHA2_256', 'sc' + @sfx), 2)), @now),
                (@subjectPerson, @t, N'Person', N'PE', N'12345678', N'Jane Roe', N'jane roe', LOWER(CONVERT(CHAR(64), HASHBYTES('SHA2_256', 'sp' + @sfx), 2)), @now);

            INSERT INTO radar.screening_requests (id, tenant_id, application_id, external_reference, request_hash, status, requested_at, completed_at, requested_by, origin) VALUES
                (@userScreening, @t, @app, 'supplier:' + LOWER(CONVERT(CHAR(36), @company)), REPLICATE('a', 64), N'Completed', @now, @now, @searcherEmail, N'Manual'),
                (@integrationScreening, @t, @app, 'supplier:' + LOWER(CONVERT(CHAR(36), @person)), REPLICATE('b', 64), N'Completed', @now, @now, @appCode, N'Manual'),
                (@monitoringScreening, @t, @app, 'supplier:' + LOWER(CONVERT(CHAR(36), @company)), REPLICATE('c', 64), N'Completed', @now, @now, @appCode, N'Automatic'),
                (@looseScreening, @t, @app, N'invoice-42', REPLICATE('d', 64), N'Completed', @now, @now, @appCode, N'Manual');

            UPDATE radar.suppliers SET last_screening_id = @userScreening WHERE id = @company;

            INSERT INTO radar.screening_subjects (id, tenant_id, screening_request_id, subject_id, role, ordinal) VALUES
                (@linkUser, @t, @userScreening, @subjectCompany, N'Subject', 0),
                (@linkIntegration, @t, @integrationScreening, @subjectPerson, N'Subject', 0);

            INSERT INTO radar.source_searches (id, tenant_id, screening_request_id, screening_subject_id, subject_id, source_id, status, created_at) VALUES
                (@searchUser, @t, @userScreening, @linkUser, @subjectCompany, @source, N'Completed', @now),
                (@searchIntegration, @t, @integrationScreening, @linkIntegration, @subjectPerson, @source, N'Completed', @now);

            INSERT INTO radar.source_results (id, tenant_id, subject_id, source_id, source_search_id, has_matches, match_count, summary, payload, payload_schema_version, retrieved_at, expires_at) VALUES
                (@resultUser, @t, @subjectCompany, @source, @searchUser, 1, 2, N'secret summary', N'{"secret":"payload"}', 1, @now, DATEADD(DAY, 30, @now)),
                (@resultIntegration, @t, @subjectPerson, @source, @searchIntegration, 0, 0, NULL, N'{}', 1, @now, DATEADD(DAY, 30, @now));
            UPDATE radar.source_searches SET source_result_id = @resultUser WHERE id = @searchUser;
            UPDATE radar.source_searches SET source_result_id = @resultIntegration WHERE id = @searchIntegration;

            INSERT INTO radar.findings (id, tenant_id, source_result_id, source_id, ordinal, finding_type, risk_category, severity, matched_name, matched_document, description, url) VALUES
                (NEWID(), @t, @resultUser, @source, 0, N'Sanction', N'sanctions', N'High', N'Acme Mining SAC', N'20100000001', N'secret description', N'https://example.test/a'),
                (NEWID(), @t, @resultUser, @source, 1, N'Sanction', N'sanctions', N'Medium', N'Acme Mining', NULL, N'secret description', NULL);

            INSERT INTO radar.monitoring_runs (id, tenant_id, application_id, window_key, run_trigger, status, started_at, completed_at, suppliers_total, suppliers_changed, schedule_frequency) VALUES
                (@firstRun, @t, @app, N'first:' + @sfx, N'Manual', N'Completed', @now, @now, 1, 0, NULL),
                (@run, @t, @app, N'second:' + @sfx, N'Scheduled', N'Completed', @now, @now, 1, 1, N'Weekly');
            INSERT INTO radar.monitoring_schedules (id, tenant_id, application_id, name, is_default, is_enabled, frequency, time_of_day, time_zone, day_of_week, day_of_month, created_at, updated_at) VALUES
                (@schedule, @t, @app, N'Weekly', 0, 1, N'Weekly', N'03:00', N'UTC', 1, 1, @now, @now);
            INSERT INTO radar.monitoring_windows (id, tenant_id, schedule_id, due_at, frequency, status, monitoring_run_id, created_at) VALUES
                (NEWID(), @t, @schedule, DATEADD(SECOND, -90, @now), N'Weekly', N'Executed', @run, @now),
                (NEWID(), @t, @schedule, DATEADD(DAY, -7, @now), N'Weekly', N'Missed', NULL, @now);
            INSERT INTO radar.supplier_changes (id, tenant_id, monitoring_run_id, supplier_id, supplier_name, screening_id, change_kind, previous_risk_level, risk_level, created_at) VALUES
                (NEWID(), @t, @run, @company, N'Acme Mining SAC', @monitoringScreening, N'Changed', N'Low', N'High', @now);
            INSERT INTO radar.monitoring_run_exclusions (id, tenant_id, monitoring_run_id, supplier_id, reason, covered_by_run_id, created_at) VALUES
                (NEWID(), @t, @run, @person, N'Covered', @firstRun, @now),
                (NEWID(), @t, @run, @cut, N'OverLimit', NULL, @now)
            """,
            ("@t", tenantId), ("@app", applicationId), ("@appCode", application), ("@sfx", suffix), ("@source", RadarFixture.OfacSourceId),
            ("@linkedId", data.LinkedUserId), ("@linkedEmail", data.LinkedUserEmail), ("@searcherId", data.SearcherId), ("@searcherEmail", data.SearcherEmail),
            ("@company", data.Company), ("@person", data.Person), ("@cut", data.CompanyCut),
            ("@subjectCompany", Guid.NewGuid()), ("@subjectPerson", Guid.NewGuid()),
            ("@userScreening", data.UserScreening), ("@integrationScreening", data.IntegrationScreening), ("@monitoringScreening", data.MonitoringScreening), ("@looseScreening", data.LooseScreening),
            ("@linkUser", Guid.NewGuid()), ("@linkIntegration", Guid.NewGuid()), ("@searchUser", Guid.NewGuid()), ("@searchIntegration", Guid.NewGuid()),
            ("@resultUser", Guid.NewGuid()), ("@resultIntegration", Guid.NewGuid()),
            ("@schedule", Guid.NewGuid()), ("@firstRun", data.FirstRun), ("@run", data.Run));
        return data;
    }
}
