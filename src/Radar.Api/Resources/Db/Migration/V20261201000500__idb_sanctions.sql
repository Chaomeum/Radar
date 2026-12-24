-- Cuarto lote: BID (Banco Interamericano de Desarrollo), firmas e individuos sancionados, por su portal de datos abiertos.

DECLARE @now DATETIMEOFFSET = SYSDATETIMEOFFSET();

INSERT INTO radar.sources (id, code, name, description, country, category, execution_profile, subject_types,
    cache_ttl_hours, timeout_seconds, max_concurrency, payload_schema_version, settings, is_active, created_at, updated_at)
VALUES
    ('50000000-0000-4000-8000-000000000012', N'IDB', N'BID - Firmas e individuos sancionados',
        N'Empresas y personas inhabilitadas o sancionadas por el Banco Interamericano de Desarrollo por prácticas prohibidas (fraude, corrupción, colusión, coerción).',
        N'INT', N'Sanctions', N'Http', N'Person,Company', 24, 120, 2, 1,
        N'{"datastoreUrl":"https://data.iadb.org/api/3/action/datastore_search?resource_id=cd0bd9ac-18c6-44bc-8592-9be468c2efd9&limit=5000","detailsUrl":"https://www.iadb.org/en/who-we-are/transparency/sanctions-system","listCacheHours":6,"minScore":85,"maxMatches":25}',
        1, @now, @now);
