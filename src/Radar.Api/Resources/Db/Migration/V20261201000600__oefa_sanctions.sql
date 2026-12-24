-- Quinto lote: OEFA (Perú), procedimientos administrativos sancionadores ambientales, desde su portal de datos abiertos.

DECLARE @now DATETIMEOFFSET = SYSDATETIMEOFFSET();

INSERT INTO radar.sources (id, code, name, description, country, category, execution_profile, subject_types,
    cache_ttl_hours, timeout_seconds, max_concurrency, payload_schema_version, settings, is_active, created_at, updated_at)
VALUES
    ('50000000-0000-4000-8000-000000000013', N'OEFA', N'OEFA - Sanciones ambientales (Perú)',
        N'Procedimientos administrativos sancionadores del Organismo de Evaluación y Fiscalización Ambiental del Perú: administrado, infracción y sanción.',
        N'PE', N'Sanctions', N'Http', N'Person,Company', 24, 120, 2, 1,
        N'{"listUrl":"https://datosabiertos.oefa.gob.pe/rest/datastreams/294458/data.csv","detailsUrl":"https://datosabiertos.oefa.gob.pe/dataviews/262241/registros-actos-administrativos/","listCacheHours":12,"minScore":85,"maxMatches":25}',
        1, @now, @now);
