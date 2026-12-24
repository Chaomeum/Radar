using Microsoft.EntityFrameworkCore;

namespace Radar.Api.Infrastructure.Persistence;

/// <summary>
/// The demo clients (<c>demo-a</c>, <c>demo-b</c>) and the application <c>radar-dev-local</c>. They exist only in Development: no migration
/// creates them (audit SEC-014), so QA, staging and production never hold them. Idempotent: it also reactivates them if a migration retired them.
/// </summary>
internal static class DevelopmentSeed
{
    private const string Script = """
        DECLARE @now DATETIMEOFFSET = SYSDATETIMEOFFSET();
        DECLARE @a UNIQUEIDENTIFIER = '7e000000-0000-4000-8000-000000000001', @b UNIQUEIDENTIFIER = '7e000000-0000-4000-8000-000000000002';
        DECLARE @app UNIQUEIDENTIFIER = 'a0000000-0000-4000-8000-000000000001';

        IF NOT EXISTS (SELECT 1 FROM radar.tenants WHERE id = @a)
            INSERT INTO radar.tenants (id, code, name, is_active, created_at, updated_at) VALUES (@a, N'demo-a', N'Demo client A', 1, @now, @now);
        IF NOT EXISTS (SELECT 1 FROM radar.tenants WHERE id = @b)
            INSERT INTO radar.tenants (id, code, name, is_active, created_at, updated_at) VALUES (@b, N'demo-b', N'Demo client B', 1, @now, @now);
        UPDATE radar.tenants SET is_active = 1, updated_at = @now WHERE id IN (@a, @b) AND is_active = 0;

        IF NOT EXISTS (SELECT 1 FROM radar.applications WHERE id = @app)
            INSERT INTO radar.applications (id, code, name, entra_app_id, webhook_url, webhook_secret_ref, is_active, created_at, updated_at)
            VALUES (@app, N'radar-dev-local', N'Radar (local development)', NULL, NULL, N'radar-dev-local', 1, @now, @now);
        UPDATE radar.applications SET is_active = 1, updated_at = @now WHERE id = @app AND is_active = 0;

        INSERT INTO radar.application_tenants (application_id, tenant_id, linked_at)
        SELECT @app, t.id, @now FROM (VALUES (@a), (@b)) AS t (id)
        WHERE NOT EXISTS (SELECT 1 FROM radar.application_tenants WHERE application_id = @app AND tenant_id = t.id);

        -- demo-a uses OFAC, ONU, SUNAT and AM; demo-b uses OFAC, ONU and AM.
        INSERT INTO radar.tenant_sources (application_id, tenant_id, source_id, selected_at)
        SELECT @app, v.tenant_id, v.source_id, @now
        FROM (VALUES
            (@a, CAST('50000000-0000-4000-8000-000000000001' AS UNIQUEIDENTIFIER)),
            (@a, CAST('50000000-0000-4000-8000-000000000002' AS UNIQUEIDENTIFIER)),
            (@a, CAST('50000000-0000-4000-8000-000000000003' AS UNIQUEIDENTIFIER)),
            (@a, CAST('50000000-0000-4000-8000-000000000005' AS UNIQUEIDENTIFIER)),
            (@b, CAST('50000000-0000-4000-8000-000000000001' AS UNIQUEIDENTIFIER)),
            (@b, CAST('50000000-0000-4000-8000-000000000002' AS UNIQUEIDENTIFIER)),
            (@b, CAST('50000000-0000-4000-8000-000000000005' AS UNIQUEIDENTIFIER))) AS v (tenant_id, source_id)
        WHERE EXISTS (SELECT 1 FROM radar.sources WHERE id = v.source_id)
          AND NOT EXISTS (SELECT 1 FROM radar.tenant_sources WHERE application_id = @app AND tenant_id = v.tenant_id AND source_id = v.source_id);

        -- Personas to try the portal without Entra (header X-Radar-User): an EY admin and a person of client demo-a.
        DECLARE @admin UNIQUEIDENTIFIER = '7f000000-0000-4000-8000-000000000001', @client UNIQUEIDENTIFIER = '7f000000-0000-4000-8000-000000000002';
        IF NOT EXISTS (SELECT 1 FROM radar.users WHERE id = @admin)
            INSERT INTO radar.users (id, email, display_name, role, is_active, created_at, updated_at)
            VALUES (@admin, N'dev.admin@radar.local', N'Dev admin (EY)', N'Admin', 1, @now, @now);
        IF NOT EXISTS (SELECT 1 FROM radar.users WHERE id = @client)
            INSERT INTO radar.users (id, email, display_name, role, is_active, created_at, updated_at)
            VALUES (@client, N'dev.client@radar.local', N'Dev client (demo-a)', N'Client', 1, @now, @now);
        INSERT INTO radar.portal_user_tenants (user_id, tenant_id, linked_at)
        SELECT @client, @a, @now WHERE NOT EXISTS (SELECT 1 FROM radar.portal_user_tenants WHERE user_id = @client AND tenant_id = @a);
        """;

    /// <summary>Loads the development data when the host runs in Development; does nothing in any other environment.</summary>
    /// <param name="app">The host, after the migrations.</param>
    public static async Task SeedDevelopmentDataAsync(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        if (!app.Environment.IsDevelopment())
        {
            return;
        }

        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<RadarDbContext>();
        await db.Database.ExecuteSqlRawAsync(Script);
    }
}
