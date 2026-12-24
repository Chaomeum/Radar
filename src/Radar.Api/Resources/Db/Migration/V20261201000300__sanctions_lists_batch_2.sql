-- Segundo lote del catálogo de fuentes: listas de sanciones de descarga directa (UE, Reino Unido, BIS de EE. UU. y Francia).
-- Siguen el patrón de OFAC y ONU: la lista se descarga, se guarda en memoria y se compara por nombre y documento.

DECLARE @now DATETIMEOFFSET = SYSDATETIMEOFFSET();

INSERT INTO radar.sources (id, code, name, description, country, category, execution_profile, subject_types,
    cache_ttl_hours, timeout_seconds, max_concurrency, payload_schema_version, settings, is_active, created_at, updated_at)
VALUES
    ('50000000-0000-4000-8000-000000000006', N'UE', N'UE - Lista consolidada de sanciones financieras',
        N'Lista consolidada de personas, grupos y entidades sujetos a sanciones financieras de la Unión Europea (Financial Sanctions Files).',
        N'INT', N'Sanctions', N'Http', N'Person,Company', 24, 120, 2, 1,
        N'{"listUrl":"https://webgate.ec.europa.eu/fsd/fsf/public/files/xmlFullSanctionsList_1_1/content?token=dG9rZW4tMjAxNw","detailsUrl":"https://www.sanctionsmap.eu/#/main","listCacheHours":6,"minScore":85,"maxMatches":25}',
        1, @now, @now),
    ('50000000-0000-4000-8000-000000000007', N'UK', N'Reino Unido - Lista de sanciones (OFSI/FCDO)',
        N'Lista de sanciones del Reino Unido, la consolidada que reemplazó a la de OFSI: congelamiento de activos, prohibiciones de viaje y otras medidas.',
        N'INT', N'Sanctions', N'Http', N'Person,Company', 24, 120, 2, 1,
        N'{"listUrl":"https://sanctionslist.fcdo.gov.uk/docs/UK-Sanctions-List.xml","detailsUrl":"https://www.gov.uk/government/publications/the-uk-sanctions-list","listCacheHours":6,"minScore":85,"maxMatches":25}',
        1, @now, @now),
    ('50000000-0000-4000-8000-000000000008', N'BIS', N'BIS (EE. UU.) - Denied Persons List',
        N'Personas y empresas a las que el Bureau of Industry and Security de EE. UU. prohíbe participar en exportaciones sujetas a sus regulaciones.',
        N'INT', N'Sanctions', N'Http', N'Person,Company', 24, 90, 2, 1,
        N'{"pageUrl":"https://www.bis.gov/licensing/end-user-guidance/denied-persons-list-dpl","listCacheHours":6,"minScore":85,"maxMatches":25}',
        1, @now, @now),
    ('50000000-0000-4000-8000-000000000009', N'FR', N'Francia - Liste Unique (Tesoro)',
        N'Registro nacional de congelamiento de activos de la Dirección General del Tesoro de Francia, que incluye las designaciones de la ONU y la UE.',
        N'INT', N'Sanctions', N'Http', N'Person,Company', 24, 120, 2, 1,
        N'{"listUrl":"https://gels-avoirs.dgtresor.gouv.fr/ApiPublic/api/v1/publication/derniere-publication-flux-json","detailsUrl":"https://gels-avoirs.dgtresor.gouv.fr/","listCacheHours":6,"minScore":85,"maxMatches":25}',
        1, @now, @now);
