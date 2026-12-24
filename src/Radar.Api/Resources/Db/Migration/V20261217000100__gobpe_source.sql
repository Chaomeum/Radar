-- gob.pe (Plataforma del Estado Peruano): notas de prensa, normas, resoluciones e informes publicados por las entidades del Estado.

DECLARE @now DATETIMEOFFSET = SYSDATETIMEOFFSET();

INSERT INTO radar.sources (id, code, name, description, country, category, execution_profile, subject_types,
    cache_ttl_hours, timeout_seconds, max_concurrency, payload_schema_version, settings, is_active, created_at, updated_at)
VALUES
    ('50000000-0000-4000-8000-000000000074', N'GOBPE', N'gob.pe - Plataforma del Estado Peruano',
        N'Busca el nombre en gob.pe: notas de prensa, normas, resoluciones e informes de ministerios, reguladores y municipalidades. Solo las publicaciones adversas generan hallazgos.',
        N'PE', N'Regulatory', N'Http', N'Person,Company', 24, 120, 2, 1,
        N'{"baseUrl":"https://www.gob.pe","maxPages":3,"maxClassifications":30,"minMentionScore":0.5,"minRelevance":0.6,"maxFindings":20,"usesRiskTaxonomy":true}',
        1, @now, @now);
