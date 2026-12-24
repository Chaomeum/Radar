using Microsoft.Data.SqlClient;
using Testcontainers.MsSql;

namespace Radar.IntegrationTests.Infrastructure;

/// <summary>One SQL Server container and one API host shared by every integration test.</summary>
public sealed class RadarFixture : IAsyncLifetime
{
    /// <summary>The OFAC source seeded by the catalog migration.</summary>
    public static readonly Guid OfacSourceId = Guid.Parse("50000000-0000-4000-8000-000000000001");

    private readonly MsSqlContainer _sql = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest").Build();
    private RadarApiFactory? _factory;
    private RadarApiFactory? _apiKeysFactory;

    /// <summary>The API host; its start applies the migrations.</summary>
    public RadarApiFactory Factory => _factory ?? throw new InvalidOperationException("The fixture was not initialized.");

    /// <summary>A second API host on the same database with <c>Radar:ApiKeys:Enabled</c> on.</summary>
    public RadarApiFactory ApiKeysFactory => _apiKeysFactory ?? throw new InvalidOperationException("The fixture was not initialized.");

    /// <summary>Connection string of the container.</summary>
    public string ConnectionString => _sql.GetConnectionString();

    public async Task InitializeAsync()
    {
        await _sql.StartAsync().ConfigureAwait(false);
        _factory = new RadarApiFactory(ConnectionString);
        // Building the client starts the host, which runs the migrations.
        _factory.CreateClient().Dispose();
        _apiKeysFactory = new RadarApiFactory(ConnectionString, apiKeysEnabled: true);
        _apiKeysFactory.CreateClient().Dispose();
    }

    public async Task DisposeAsync()
    {
        if (_apiKeysFactory is not null)
        {
            await _apiKeysFactory.DisposeAsync().ConfigureAwait(false);
        }

        if (_factory is not null)
        {
            await _factory.DisposeAsync().ConfigureAwait(false);
        }

        await _sql.DisposeAsync().ConfigureAwait(false);
    }

    /// <summary>Creates a tenant and an application linked to it that has chosen OFAC; returns their codes.</summary>
    public async Task<(string Application, string Tenant)> SeedTenantAsync(string suffix)
    {
        var application = $"app-{suffix}";
        var tenant = $"tenant-{suffix}";
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync().ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            DECLARE @tenantId UNIQUEIDENTIFIER = NEWID(), @applicationId UNIQUEIDENTIFIER = NEWID();
            INSERT INTO radar.tenants (id, code, name, is_active, created_at, updated_at) VALUES (@tenantId, @tenant, @tenant, 1, SYSDATETIMEOFFSET(), SYSDATETIMEOFFSET());
            INSERT INTO radar.applications (id, code, name, is_active, created_at, updated_at) VALUES (@applicationId, @application, @application, 1, SYSDATETIMEOFFSET(), SYSDATETIMEOFFSET());
            INSERT INTO radar.application_tenants (application_id, tenant_id, linked_at) VALUES (@applicationId, @tenantId, SYSDATETIMEOFFSET());
            INSERT INTO radar.tenant_sources (application_id, tenant_id, source_id, selected_at) VALUES (@applicationId, @tenantId, @sourceId, SYSDATETIMEOFFSET());
            """;
        command.Parameters.AddWithValue("@tenant", tenant);
        command.Parameters.AddWithValue("@application", application);
        command.Parameters.AddWithValue("@sourceId", OfacSourceId);
        await command.ExecuteNonQueryAsync().ConfigureAwait(false);
        return (application, tenant);
    }

    /// <summary>Inserts an API key of the application directly (the admin API is tested elsewhere) and returns the complete key.</summary>
    public async Task<string> SeedApiKeyAsync(string application, string roles = "Screenings.Create,Screenings.Read", TimeSpan? expiresIn = null, bool revoked = false, DateTimeOffset? lastUsedAt = null)
    {
        var (keyId, key) = Radar.Api.Admin.ApiKeySecrets.Generate();
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync().ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO radar.application_api_keys (id, application_id, key_id, key_hash, roles, created_at, created_by, expires_at, revoked_at, revoked_by, last_used_at)
            SELECT NEWID(), id, @keyId, @hash, @roles, SYSDATETIMEOFFSET(), 'tests', DATEADD(SECOND, @seconds, SYSDATETIMEOFFSET()),
                CASE WHEN @revoked = 1 THEN SYSDATETIMEOFFSET() END, CASE WHEN @revoked = 1 THEN 'tests' END, @lastUsed
            FROM radar.applications WHERE code = @application;
            """;
        command.Parameters.AddWithValue("@keyId", keyId);
        command.Parameters.AddWithValue("@hash", Radar.Api.Admin.ApiKeySecrets.Hash(key));
        command.Parameters.AddWithValue("@roles", roles);
        command.Parameters.AddWithValue("@seconds", (int)(expiresIn ?? TimeSpan.FromDays(30)).TotalSeconds);
        command.Parameters.AddWithValue("@revoked", revoked ? 1 : 0);
        command.Parameters.AddWithValue("@lastUsed", (object?)lastUsedAt ?? DBNull.Value);
        command.Parameters.AddWithValue("@application", application);
        await command.ExecuteNonQueryAsync().ConfigureAwait(false);
        return key;
    }

    /// <summary>Links one more application to an existing tenant, with OFAC selected.</summary>
    public async Task<string> SeedSiblingApplicationAsync(string tenant, string suffix)
    {
        var application = $"app-{suffix}";
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync().ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            DECLARE @tenantId UNIQUEIDENTIFIER = (SELECT id FROM radar.tenants WHERE code = @tenant), @applicationId UNIQUEIDENTIFIER = NEWID();
            INSERT INTO radar.applications (id, code, name, is_active, created_at, updated_at) VALUES (@applicationId, @application, @application, 1, SYSDATETIMEOFFSET(), SYSDATETIMEOFFSET());
            INSERT INTO radar.application_tenants (application_id, tenant_id, linked_at) VALUES (@applicationId, @tenantId, SYSDATETIMEOFFSET());
            INSERT INTO radar.tenant_sources (application_id, tenant_id, source_id, selected_at) VALUES (@applicationId, @tenantId, @sourceId, SYSDATETIMEOFFSET());
            """;
        command.Parameters.AddWithValue("@tenant", tenant);
        command.Parameters.AddWithValue("@application", application);
        command.Parameters.AddWithValue("@sourceId", OfacSourceId);
        await command.ExecuteNonQueryAsync().ConfigureAwait(false);
        return application;
    }

    /// <summary>Gives the first search of a screening a result with one evidence file and returns the id of the evidence.</summary>
    public async Task<Guid> SeedEvidenceAsync(Guid screeningId, string tenant)
    {
        var evidenceId = Guid.NewGuid();
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync().ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            DECLARE @resultId UNIQUEIDENTIFIER = NEWID(), @searchId UNIQUEIDENTIFIER = (SELECT TOP 1 id FROM radar.source_searches WHERE screening_request_id = @screening);
            INSERT INTO radar.source_results (id, tenant_id, subject_id, source_id, source_search_id, has_matches, match_count, payload, payload_schema_version, retrieved_at, expires_at)
            SELECT @resultId, tenant_id, subject_id, source_id, id, 0, 0, '{}', 1, SYSDATETIMEOFFSET(), SYSDATETIMEOFFSET() FROM radar.source_searches WHERE id = @searchId;
            UPDATE radar.source_searches SET source_result_id = @resultId WHERE id = @searchId;
            INSERT INTO radar.evidences (id, tenant_id, source_result_id, ordinal, kind, blob_path, content_hash, created_at)
            SELECT @evidenceId, tenant_id, @resultId, 0, 'Html', @path, 'sha256:test', SYSDATETIMEOFFSET() FROM radar.source_searches WHERE id = @searchId;
            """;
        command.Parameters.AddWithValue("@screening", screeningId);
        command.Parameters.AddWithValue("@evidenceId", evidenceId);
        command.Parameters.AddWithValue("@path", $"{Radar.Contracts.EvidenceFolders.Of(tenant)}/{evidenceId}.html");
        await command.ExecuteNonQueryAsync().ConfigureAwait(false);
        return evidenceId;
    }

    /// <summary>Makes the first search of a screening reuse (as a cached result) the result that holds an evidence.</summary>
    public async Task ReuseResultOfEvidenceAsync(Guid screeningId, Guid evidenceId)
    {
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync().ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE radar.source_searches SET source_result_id = (SELECT source_result_id FROM radar.evidences WHERE id = @evidenceId)
            WHERE id = (SELECT TOP 1 id FROM radar.source_searches WHERE screening_request_id = @screening);
            """;
        command.Parameters.AddWithValue("@screening", screeningId);
        command.Parameters.AddWithValue("@evidenceId", evidenceId);
        await command.ExecuteNonQueryAsync().ConfigureAwait(false);
    }

    /// <summary>Runs a scalar query against the database of the API.</summary>
    public async Task<T> ScalarAsync<T>(string sql, params (string Name, object Value)[] parameters)
    {
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync().ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        return (T)(await command.ExecuteScalarAsync().ConfigureAwait(false))!;
    }
}
