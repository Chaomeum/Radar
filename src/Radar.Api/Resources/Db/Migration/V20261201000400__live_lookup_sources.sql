-- Tercer lote: fuentes de consulta en vivo por API (SECOP I de Colombia e ICIJ Offshore Leaks).

DECLARE @now DATETIMEOFFSET = SYSDATETIMEOFFSET();

INSERT INTO radar.sources (id, code, name, description, country, category, execution_profile, subject_types,
    cache_ttl_hours, timeout_seconds, max_concurrency, payload_schema_version, settings, is_active, created_at, updated_at)
VALUES
    ('50000000-0000-4000-8000-000000000010', N'SECOP', N'SECOP I - Multas y sanciones (Colombia)',
        N'Multas y sanciones a contratistas del Estado colombiano publicadas por Colombia Compra Eficiente en datos.gov.co.',
        N'CO', N'Sanctions', N'Http', N'Person,Company', 24, 60, 2, 1,
        N'{"endpoint":"https://www.datos.gov.co/resource/4n4q-k399.json","detailsUrl":"https://www.datos.gov.co/d/4n4q-k399","minScore":85,"maxMatches":25}',
        1, @now, @now),
    ('50000000-0000-4000-8000-000000000011', N'ICIJ', N'ICIJ - Offshore Leaks Database',
        N'Entidades, funcionarios e intermediarios de los Panama, Paradise y Pandora Papers y otras filtraciones del ICIJ. Aparecer no implica una irregularidad.',
        N'INT', N'AdverseMedia', N'Http', N'Person,Company', 24, 60, 2, 1,
        N'{"endpoint":"https://offshoreleaks.icij.org/api/v1/reconcile","nodeUrl":"https://offshoreleaks.icij.org/nodes/","minScore":85,"maxMatches":25}',
        1, @now, @now);
