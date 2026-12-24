-- SMV - Sanciones impuestas por supervisado (Peru). Solo empresas: la pagina publica la lista de personas juridicas.

DECLARE @now DATETIMEOFFSET = SYSDATETIMEOFFSET();

INSERT INTO radar.sources (id, code, name, description, country, category, execution_profile, subject_types,
    cache_ttl_hours, timeout_seconds, max_concurrency, payload_schema_version, settings, is_active, created_at, updated_at)
VALUES
    ('50000000-0000-4000-8000-00000000003a', N'SMV', N'SMV - Sanciones impuestas por supervisado',
        N'Sanciones impuestas por la Superintendencia del Mercado de Valores a empresas supervisadas desde 2008. Busca por nombre.', N'PE', N'Sanctions', N'Http', N'Company', 24, 120, 2, 1,
        N'{"since":"01/01/2008","listCacheHours":12,"minScore":85,"maxMatches":25}', 1, @now, @now);

INSERT INTO radar.tenant_sources (tenant_id, source_id, selected_at, application_id)
SELECT ts.tenant_id, s.id, @now, ts.application_id
FROM radar.tenant_sources ts
JOIN radar.sources sunat ON sunat.id = ts.source_id AND sunat.code = N'SUNAT'
CROSS JOIN radar.sources s
WHERE s.code = N'SMV';
