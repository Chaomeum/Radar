-- Fuentes de Peru con API publica de OSCE (sin captcha): ficha de proveedor y contratos con el Estado. Busqueda por RUC.

DECLARE @now DATETIMEOFFSET = SYSDATETIMEOFFSET();

INSERT INTO radar.sources (id, code, name, description, country, category, execution_profile, subject_types,
    cache_ttl_hours, timeout_seconds, max_concurrency, payload_schema_version, settings, is_active, created_at, updated_at)
VALUES
    ('50000000-0000-4000-8000-000000000031', N'OSCEPROV', N'OSCE - Proveedores del Estado',
        N'Ficha del proveedor en OSCE: habilitacion, aptitud para contratar, sanciones y penalidades. Busca por RUC.', N'PE', N'Regulatory', N'Http', N'Company', 24, 60, 2, 1,
        N'{"searchField":"document","taxIdChecksum":"pe-ruc"}', 1, @now, @now),
    ('50000000-0000-4000-8000-000000000032', N'OSCECONTR', N'OSCE - Contratos con el Estado',
        N'Contratos que el proveedor ha firmado con entidades del Estado (OSCE). Busca por RUC.', N'PE', N'Regulatory', N'Http', N'Company', 24, 90, 2, 1,
        N'{"searchField":"document","taxIdChecksum":"pe-ruc","maxContracts":20}', 1, @now, @now);

INSERT INTO radar.tenant_sources (tenant_id, source_id, selected_at, application_id)
SELECT ts.tenant_id, s.id, @now, ts.application_id
FROM radar.tenant_sources ts
JOIN radar.sources sunat ON sunat.id = ts.source_id AND sunat.code = N'SUNAT'
CROSS JOIN radar.sources s
WHERE s.code IN (N'OSCEPROV', N'OSCECONTR');
