-- Sexto lote: INTERPOL (notificaciones rojas). Es la primera fuente del worker Python: el servicio publico bloquea clientes sin huella de navegador.

DECLARE @now DATETIMEOFFSET = SYSDATETIMEOFFSET();

INSERT INTO radar.sources (id, code, name, description, country, category, execution_profile, subject_types,
    cache_ttl_hours, timeout_seconds, max_concurrency, payload_schema_version, settings, is_active, created_at, updated_at)
VALUES
    ('50000000-0000-4000-8000-000000000014', N'INTERPOL', N'INTERPOL - Notificaciones rojas',
        N'Personas buscadas internacionalmente por INTERPOL (notificaciones rojas). Solo aplica a personas.',
        N'INT', N'Sanctions', N'Python', N'Person', 24, 120, 2, 1,
        N'{"minScore":85,"maxMatches":25,"pageSize":160}',
        1, @now, @now);
