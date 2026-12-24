-- Fuentes de Peru del Excel de 19 fuentes: INDECOPI, SEACE/OECE, Contraloria (Ley 29622 y 31288) y SUNAT cobranza coactiva.
-- Las credenciales de INDECOPI y SEACE son las de las aplicaciones publicas de sus sitios.

DECLARE @now DATETIMEOFFSET = SYSDATETIMEOFFSET();

INSERT INTO radar.sources (id, code, name, description, country, category, execution_profile, subject_types,
    cache_ttl_hours, timeout_seconds, max_concurrency, payload_schema_version, settings, is_active, created_at, updated_at)
VALUES
    ('50000000-0000-4000-8000-000000000033', N'INDECOPI', N'INDECOPI - Mira a quién le compras (denuncias y sanciones)',
        N'Denuncias, reclamos y sanciones del INDECOPI contra el proveedor. Busca por RUC o DNI.', N'PE', N'Regulatory', N'Http', N'Person,Company', 24, 60, 2, 1,
        REPLACE(N'{"searchField":"document","username":"appDPCMAQLCApi","password":"#2a#10#Laxeuduj4o5aeGM/6kvBB.athJ4G8wrzd7TbUdn5a9.U4KA.lNQJO","clientId":"MIRA_AQL_COMPRAS","clientSecret":"#2a#10#MMOgVTLqxR4SE8maWi.y5.xrqAU4CSp0L3XjzyIe.hntv68pC7akG","maxSanctions":20}', N'#', NCHAR(36)), 1, @now, @now),
    ('50000000-0000-4000-8000-000000000034', N'INDECOPIMULTA', N'INDECOPI - Mira a quién le compras (multas)',
        N'Multas impuestas por el INDECOPI al proveedor, en UIT. Busca por RUC o DNI.', N'PE', N'Regulatory', N'Http', N'Person,Company', 24, 60, 2, 1,
        REPLACE(N'{"searchField":"document","username":"appDPCMAQLCApi","password":"#2a#10#Laxeuduj4o5aeGM/6kvBB.athJ4G8wrzd7TbUdn5a9.U4KA.lNQJO","clientId":"MIRA_AQL_COMPRAS","clientSecret":"#2a#10#MMOgVTLqxR4SE8maWi.y5.xrqAU4CSp0L3XjzyIe.hntv68pC7akG","maxSanctions":20}', N'#', NCHAR(36)), 1, @now, @now),
    ('50000000-0000-4000-8000-000000000035', N'SEACEVIG', N'OECE/SEACE - Proveedores: vigencias en el RNP',
        N'Registros y vigencias del proveedor en el Registro Nacional de Proveedores. Busca por RUC.', N'PE', N'Regulatory', N'Http', N'Company', 24, 60, 2, 1,
        N'{"searchField":"document","taxIdChecksum":"pe-ruc","user":"public","password":"key"}', 1, @now, @now),
    ('50000000-0000-4000-8000-000000000036', N'SEACEPROC', N'OECE/SEACE - Proveedores: procesos recibidos',
        N'Procesos de contratación recibidos por el proveedor, por entidad y periodo. Busca por RUC.', N'PE', N'Regulatory', N'Http', N'Company', 24, 60, 2, 1,
        N'{"searchField":"document","taxIdChecksum":"pe-ruc","user":"public","password":"key"}', 1, @now, @now),
    ('50000000-0000-4000-8000-000000000037', N'CGRANTIGUA', N'Contraloría - Sanciones Ley 29622 (2011-2019)',
        N'Funcionarios y servidores con sanción vigente de la Contraloría General de la República (Ley 29622). Busca por DNI y nombre.', N'PE', N'Sanctions', N'Http', N'Person', 24, 90, 2, 1,
        N'{"pageUrl":"https://www.gob.pe/institucion/contraloria/informes-publicaciones/2706979-registro-de-sanciones-inscritas-y-vigentes","fileKey":"l29622","listCacheHours":12,"minScore":85,"maxMatches":25}', 1, @now, @now),
    ('50000000-0000-4000-8000-000000000038', N'CGRVIGENTE', N'Contraloría - Sanciones Ley 31288 (2021-2026)',
        N'Funcionarios y servidores con sanción vigente de la Contraloría General de la República (Ley 31288). Busca por DNI y nombre.', N'PE', N'Sanctions', N'Http', N'Person', 24, 90, 2, 1,
        N'{"pageUrl":"https://www.gob.pe/institucion/contraloria/informes-publicaciones/2706979-registro-de-sanciones-inscritas-y-vigentes","fileKey":"l31288","listCacheHours":12,"minScore":85,"maxMatches":25}', 1, @now, @now),
    ('50000000-0000-4000-8000-000000000039', N'SUNATCOACT', N'SUNAT - Mayores deudores en cobranza coactiva',
        N'Contribuyentes con mayor deuda exigible en cobranza coactiva y sus representantes legales. Busca por RUC y nombre.', N'PE', N'Tax', N'Http', N'Person,Company', 24, 120, 2, 1,
        N'{"listCacheHours":12,"minScore":85,"maxMatches":25}', 1, @now, @now);

INSERT INTO radar.tenant_sources (tenant_id, source_id, selected_at, application_id)
SELECT ts.tenant_id, s.id, @now, ts.application_id
FROM radar.tenant_sources ts
JOIN radar.sources sunat ON sunat.id = ts.source_id AND sunat.code = N'SUNAT'
CROSS JOIN radar.sources s
WHERE s.code IN (N'INDECOPI', N'INDECOPIMULTA', N'SEACEVIG', N'SEACEPROC', N'CGRANTIGUA', N'CGRVIGENTE', N'SUNATCOACT');
