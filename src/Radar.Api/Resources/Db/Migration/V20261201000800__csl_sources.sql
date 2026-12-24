-- Septimo lote: listas de la Consolidated Screening List de EE. UU. (trade.gov). Una descarga compartida alimenta 9 fuentes.

DECLARE @now DATETIMEOFFSET = SYSDATETIMEOFFSET();

INSERT INTO radar.sources (id, code, name, description, country, category, execution_profile, subject_types,
    cache_ttl_hours, timeout_seconds, max_concurrency, payload_schema_version, settings, is_active, created_at, updated_at)
VALUES
    ('50000000-0000-4000-8000-000000000015', N'ACN', N'Nonproliferation Sanctions - Dpto. de Estado',
        N'Sanciones de no proliferacion del Departamento de Estado de EE. UU.', N'US', N'Sanctions', N'Http', N'Person,Company', 24, 180, 2, 1,
        N'{"minScore":85,"maxMatches":25,"listCacheHours":12}', 1, @now, @now),
    ('50000000-0000-4000-8000-000000000016', N'ITAR', N'ITAR Debarred - DTC',
        N'Personas y empresas inhabilitadas para exportar articulos de defensa (ITAR).', N'US', N'Sanctions', N'Http', N'Person,Company', 24, 180, 2, 1,
        N'{"minScore":85,"maxMatches":25,"listCacheHours":12}', 1, @now, @now),
    ('50000000-0000-4000-8000-000000000017', N'EL', N'Entity List - BIS',
        N'Entidades con restricciones de exportacion del Bureau of Industry and Security.', N'US', N'Sanctions', N'Http', N'Person,Company', 24, 180, 2, 1,
        N'{"minScore":85,"maxMatches":25,"listCacheHours":12}', 1, @now, @now),
    ('50000000-0000-4000-8000-000000000018', N'UVL', N'Unverified List - BIS',
        N'Entidades cuyo uso final de exportaciones BIS no pudo verificar.', N'US', N'Sanctions', N'Http', N'Person,Company', 24, 180, 2, 1,
        N'{"minScore":85,"maxMatches":25,"listCacheHours":12}', 1, @now, @now),
    ('50000000-0000-4000-8000-000000000019', N'MEU', N'Military End User List - BIS',
        N'Usuarios finales militares sujetos a restricciones de exportacion.', N'US', N'Sanctions', N'Http', N'Person,Company', 24, 180, 2, 1,
        N'{"minScore":85,"maxMatches":25,"listCacheHours":12}', 1, @now, @now),
    ('50000000-0000-4000-8000-000000000020', N'SSI', N'Sectoral Sanctions (SSI) - OFAC',
        N'Identificaciones de sanciones sectoriales de OFAC (Tesoro de EE. UU.).', N'US', N'Sanctions', N'Http', N'Person,Company', 24, 180, 2, 1,
        N'{"minScore":85,"maxMatches":25,"listCacheHours":12}', 1, @now, @now),
    ('50000000-0000-4000-8000-000000000021', N'CMIC', N'Non-SDN CMIC - OFAC',
        N'Empresas del complejo militar-industrial chino (Non-SDN CMIC) de OFAC.', N'US', N'Sanctions', N'Http', N'Person,Company', 24, 180, 2, 1,
        N'{"minScore":85,"maxMatches":25,"listCacheHours":12}', 1, @now, @now),
    ('50000000-0000-4000-8000-000000000022', N'PLC', N'Palestinian Legislative Council - OFAC',
        N'Miembros del Consejo Legislativo Palestino sujetos a sanciones de OFAC.', N'US', N'Sanctions', N'Http', N'Person,Company', 24, 180, 2, 1,
        N'{"minScore":85,"maxMatches":25,"listCacheHours":12}', 1, @now, @now),
    ('50000000-0000-4000-8000-000000000023', N'NSMBS', N'Non-SDN Menu-Based - OFAC',
        N'Lista Non-SDN de sanciones por menu de OFAC.', N'US', N'Sanctions', N'Http', N'Person,Company', 24, 180, 2, 1,
        N'{"minScore":85,"maxMatches":25,"listCacheHours":12}', 1, @now, @now);
