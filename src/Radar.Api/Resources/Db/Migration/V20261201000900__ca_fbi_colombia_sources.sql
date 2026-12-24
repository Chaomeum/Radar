-- Octavo lote: Canada (SEMA), FBI Most Wanted y 5 datasets de sanciones de datos.gov.co (Colombia).

DECLARE @now DATETIMEOFFSET = SYSDATETIMEOFFSET();

INSERT INTO radar.sources (id, code, name, description, country, category, execution_profile, subject_types,
    cache_ttl_hours, timeout_seconds, max_concurrency, payload_schema_version, settings, is_active, created_at, updated_at)
VALUES
    ('50000000-0000-4000-8000-000000000024', N'CA', N'Canada - Sanciones autonomas (SEMA)',
        N'Lista consolidada de sanciones autonomas canadienses (Global Affairs Canada).', N'CA', N'Sanctions', N'Http', N'Person,Company', 24, 90, 2, 1,
        N'{"minScore":85,"maxMatches":25,"listCacheHours":12}', 1, @now, @now),
    ('50000000-0000-4000-8000-000000000025', N'FBI', N'FBI - Most Wanted',
        N'Personas buscadas por el FBI. Solo aplica a personas.', N'US', N'Sanctions', N'Http', N'Person', 24, 60, 2, 1,
        N'{"minScore":85,"maxMatches":25}', 1, @now, @now),
    ('50000000-0000-4000-8000-000000000026', N'SECOPII', N'SECOP II - Multas y sanciones',
        N'Multas y sanciones a proveedores del Estado en SECOP II (Colombia).', N'CO', N'Sanctions', N'Http', N'Person,Company', 24, 60, 2, 1,
        N'{"minScore":85,"maxMatches":25}', 1, @now, @now),
    ('50000000-0000-4000-8000-000000000027', N'SIC', N'SIC - Sanciones en firme',
        N'Sanciones impuestas en firme por la Superintendencia de Industria y Comercio (Colombia).', N'CO', N'Regulatory', N'Http', N'Person,Company', 24, 60, 2, 1,
        N'{"minScore":85,"maxMatches":25}', 1, @now, @now),
    ('50000000-0000-4000-8000-000000000028', N'CONTADORES', N'Junta Central de Contadores - Sanciones',
        N'Sanciones disciplinarias a contadores publicos (Colombia). Solo aplica a personas.', N'CO', N'Regulatory', N'Http', N'Person', 24, 60, 2, 1,
        N'{"minScore":85,"maxMatches":25}', 1, @now, @now),
    ('50000000-0000-4000-8000-000000000029', N'SIRI', N'Procuraduria - Antecedentes SIRI',
        N'Sanciones disciplinarias e inhabilidades registradas en el SIRI de la Procuraduria (Colombia). Solo aplica a personas.', N'CO', N'Judicial', N'Http', N'Person', 24, 60, 2, 1,
        N'{"minScore":85,"maxMatches":25}', 1, @now, @now),
    ('50000000-0000-4000-8000-000000000030', N'INVIMA', N'INVIMA - Procesos sancionatorios',
        N'Procesos sancionatorios ejecutoriados del INVIMA contra empresas y personas (Colombia).', N'CO', N'Regulatory', N'Http', N'Person,Company', 24, 60, 2, 1,
        N'{"minScore":85,"maxMatches":25}', 1, @now, @now);
