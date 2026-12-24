-- Fuentes faltantes: la lista terrorista de la UE (activa) y las fuentes sin acceso publico fiable (desactivadas, con el motivo en la descripcion).
-- Las desactivadas usan el perfil Python (como INTERPOL): no tienen scraper .NET y no se consultan hasta que se implementen y se reactiven
-- (PATCH /api/v1/admin/sources/{code} con isActive = true).

DECLARE @now DATETIMEOFFSET = SYSDATETIMEOFFSET();

INSERT INTO radar.sources (id, code, name, description, country, category, execution_profile, subject_types,
    cache_ttl_hours, timeout_seconds, max_concurrency, payload_schema_version, settings, is_active, created_at, updated_at)
VALUES
    ('50000000-0000-4000-8000-000000000040', N'UETERR', N'UE - Lista de terroristas (CP 931)',
        N'Personas, grupos y entidades de la lista terrorista de la Union Europea (programa TERR de los Financial Sanctions Files).',
        N'INT', N'Sanctions', N'Http', N'Person,Company', 24, 120, 2, 1,
        N'{"programme":"TERR","listCacheHours":6,"minScore":85,"maxMatches":25}', 1, @now, @now),
    ('50000000-0000-4000-8000-000000000041', N'ONUNC', N'ONU - Lista no consolidada',
        N'Desactivada: el Consejo de Seguridad no publica un archivo de lista no consolidada distinto de la consolidada (fuente ONU).',
        N'INT', N'Sanctions', N'Python', N'Person,Company', 24, 120, 2, 1, N'{}', 0, @now, @now),
    ('50000000-0000-4000-8000-000000000042', N'GAFI', N'GAFI/FATF - Paises de alto riesgo y bajo monitoreo',
        N'Desactivada: el sitio del GAFI responde 403 a clientes automatizados (anti-bot); requiere worker Python.',
        N'INT', N'Regulatory', N'Python', N'Company', 24, 120, 2, 1, N'{}', 0, @now, @now),
    ('50000000-0000-4000-8000-000000000043', N'OTORONGO', N'Otorongo - Candidatos',
        N'Desactivada: el sitio no es accesible de forma publica y estable desde el servicio.',
        N'PE', N'Judicial', N'Python', N'Person', 24, 120, 2, 1, N'{}', 0, @now, @now),
    ('50000000-0000-4000-8000-000000000044', N'MINJUSLJ', N'Minjus - Empresas involucradas en Lava Jato',
        N'Desactivada: la informacion se publica como comunicados y PDF sin formato estable ni identificador tributario.',
        N'PE', N'Judicial', N'Python', N'Company', 24, 120, 2, 1, N'{}', 0, @now, @now),
    ('50000000-0000-4000-8000-000000000045', N'FTO', N'EE. UU. - Foreign Terrorist Organizations designadas',
        N'Desactivada: state.gov responde 403 a clientes automatizados (anti-bot); requiere worker Python.',
        N'US', N'Sanctions', N'Python', N'Company', 24, 120, 2, 1, N'{}', 0, @now, @now),
    ('50000000-0000-4000-8000-000000000046', N'FTODELIST', N'EE. UU. - Foreign Terrorist Organizations retiradas',
        N'Desactivada: state.gov responde 403 a clientes automatizados (anti-bot); requiere worker Python.',
        N'US', N'Sanctions', N'Python', N'Company', 24, 120, 2, 1, N'{}', 0, @now, @now),
    ('50000000-0000-4000-8000-000000000047', N'TEL', N'EE. UU. - Terrorist Exclusion List',
        N'Desactivada: state.gov responde 403 a clientes automatizados (anti-bot); requiere worker Python.',
        N'US', N'Sanctions', N'Python', N'Person,Company', 24, 120, 2, 1, N'{}', 0, @now, @now),
    ('50000000-0000-4000-8000-000000000048', N'DIE', N'EE. UU. - Designated Individuals and Entities (Departamento de Estado)',
        N'Desactivada: state.gov responde 403 a clientes automatizados (anti-bot); requiere worker Python.',
        N'US', N'Sanctions', N'Python', N'Person,Company', 24, 120, 2, 1, N'{}', 0, @now, @now),
    ('50000000-0000-4000-8000-000000000049', N'FINRA', N'FINRA - Acciones disciplinarias',
        N'Desactivada: la busqueda de acciones disciplinarias no tiene API publica documentada.',
        N'US', N'Regulatory', N'Python', N'Person,Company', 24, 120, 2, 1, N'{}', 0, @now, @now),
    ('50000000-0000-4000-8000-000000000050', N'PCAOB', N'PCAOB - Sancionados',
        N'Desactivada: el listado de acciones es HTML paginado sin formato descargable; pendiente de analisis.',
        N'US', N'Regulatory', N'Python', N'Person,Company', 24, 120, 2, 1, N'{}', 0, @now, @now),
    ('50000000-0000-4000-8000-000000000051', N'DEA', N'DEA - Fugitivos',
        N'Desactivada: dea.gov responde 403 a clientes automatizados (anti-bot); requiere worker Python.',
        N'US', N'Judicial', N'Python', N'Person', 24, 120, 2, 1, N'{}', 0, @now, @now),
    ('50000000-0000-4000-8000-000000000052', N'FCPA', N'FCPA Cases (DOJ/SEC)',
        N'Desactivada: sec.gov responde 403 y la pagina del DOJ cambio de ubicacion; requiere worker Python.',
        N'US', N'Regulatory', N'Python', N'Person,Company', 24, 120, 2, 1, N'{}', 0, @now, @now),
    ('50000000-0000-4000-8000-000000000053', N'SECENF', N'SEC - Enforcement y Press Releases',
        N'Desactivada: solo hay un RSS de comunicados sin entidades estructuradas; pendiente de definir el criterio de coincidencia.',
        N'US', N'Regulatory', N'Python', N'Person,Company', 24, 120, 2, 1, N'{}', 0, @now, @now),
    ('50000000-0000-4000-8000-000000000054', N'PACO', N'PACO - Portal Anticorrupcion (Colombia)',
        N'Desactivada: pendiente de identificar los datasets abiertos equivalentes en datos.gov.co.',
        N'CO', N'Judicial', N'Python', N'Person,Company', 24, 120, 2, 1, N'{}', 0, @now, @now),
    ('50000000-0000-4000-8000-000000000055', N'DIAN', N'DIAN - Consulta (Colombia)',
        N'Desactivada: la consulta de la DIAN exige captcha.',
        N'CO', N'Regulatory', N'Python', N'Person,Company', 24, 120, 2, 1, N'{}', 0, @now, @now),
    ('50000000-0000-4000-8000-000000000056', N'SUPERSOC', N'Superintendencia de Sociedades y Resoluciones (Colombia)',
        N'Desactivada: pendiente de identificar el dataset abierto o la consulta publica.',
        N'CO', N'Regulatory', N'Python', N'Company', 24, 120, 2, 1, N'{}', 0, @now, @now),
    ('50000000-0000-4000-8000-000000000057', N'SIMEVJD', N'SIMEV - Junta Directiva (Colombia)',
        N'Desactivada: pendiente de identificar el dataset abierto de la Superintendencia Financiera.',
        N'CO', N'Regulatory', N'Python', N'Person', 24, 120, 2, 1, N'{}', 0, @now, @now),
    ('50000000-0000-4000-8000-000000000058', N'SIMEVRL', N'SIMEV - Representantes legales (Colombia)',
        N'Desactivada: pendiente de identificar el dataset abierto de la Superintendencia Financiera.',
        N'CO', N'Regulatory', N'Python', N'Person', 24, 120, 2, 1, N'{}', 0, @now, @now),
    ('50000000-0000-4000-8000-000000000059', N'SIMEVAC', N'SIMEV - Agente de cumplimiento (Colombia)',
        N'Desactivada: pendiente de identificar el dataset abierto de la Superintendencia Financiera.',
        N'CO', N'Regulatory', N'Python', N'Person', 24, 120, 2, 1, N'{}', 0, @now, @now),
    ('50000000-0000-4000-8000-000000000060', N'SIMEVCO', N'SIMEV - Contadores (Colombia)',
        N'Desactivada: pendiente de identificar el dataset abierto de la Superintendencia Financiera.',
        N'CO', N'Regulatory', N'Python', N'Person', 24, 120, 2, 1, N'{}', 0, @now, @now),
    ('50000000-0000-4000-8000-000000000061', N'SIMEVCA', N'SIMEV - Comite de auditoria (Colombia)',
        N'Desactivada: pendiente de identificar el dataset abierto de la Superintendencia Financiera.',
        N'CO', N'Regulatory', N'Python', N'Person', 24, 120, 2, 1, N'{}', 0, @now, @now),
    ('50000000-0000-4000-8000-000000000062', N'SIGEP', N'SIGEP - Informacion general y detalle (Colombia)',
        N'Desactivada: la consulta del SIGEP requiere sesion y captcha.',
        N'CO', N'Regulatory', N'Python', N'Person', 24, 120, 2, 1, N'{}', 0, @now, @now),
    ('50000000-0000-4000-8000-000000000063', N'PANAMULTA', N'Panama Compra - Empresas multadas',
        N'Desactivada: la consulta de Panama Compra es una aplicacion dinamica sin API publica documentada.',
        N'PA', N'Sanctions', N'Python', N'Company', 24, 120, 2, 1, N'{}', 0, @now, @now),
    ('50000000-0000-4000-8000-000000000064', N'PANAINHAB', N'Panama Compra - Empresas inhabilitadas',
        N'Desactivada: la consulta de Panama Compra es una aplicacion dinamica sin API publica documentada.',
        N'PA', N'Sanctions', N'Python', N'Company', 24, 120, 2, 1, N'{}', 0, @now, @now),
    ('50000000-0000-4000-8000-000000000065', N'GACETAPA', N'Gaceta Oficial de Panama (palabras clave y entidad)',
        N'Desactivada: el sitio no entrega contenido consultable sin navegador y sin busqueda publica estable.',
        N'PA', N'Regulatory', N'Python', N'Person,Company', 24, 120, 2, 1, N'{}', 0, @now, @now),
    ('50000000-0000-4000-8000-000000000066', N'GACETABO', N'Gaceta Oficial de Bolivia',
        N'Desactivada: pendiente de analisis de la busqueda del sitio.',
        N'BO', N'Regulatory', N'Python', N'Person,Company', 24, 120, 2, 1, N'{}', 0, @now, @now),
    ('50000000-0000-4000-8000-000000000067', N'RPP', N'Registro Publico de la Propiedad',
        N'Desactivada: requiere acceso con usuario y pago por consulta; la fuente depende del pais.',
        N'INT', N'Regulatory', N'Python', N'Person,Company', 24, 120, 2, 1, N'{}', 0, @now, @now),
    ('50000000-0000-4000-8000-000000000068', N'CJRD', N'Consultoria Juridica (Republica Dominicana)',
        N'Desactivada: el sitio es un portal de normativa sin consulta por persona o empresa.',
        N'DO', N'Regulatory', N'Python', N'Person,Company', 24, 120, 2, 1, N'{}', 0, @now, @now),
    ('50000000-0000-4000-8000-000000000069', N'SICOPCR', N'Sistema Integrado de Compras Publicas (Costa Rica)',
        N'Desactivada: aplicacion dinamica sin API publica documentada.',
        N'CR', N'Sanctions', N'Python', N'Company', 24, 120, 2, 1, N'{}', 0, @now, @now),
    ('50000000-0000-4000-8000-000000000070', N'VENDATA', N'Vendata (Venezuela)',
        N'Desactivada: sin acceso publico verificable.',
        N'VE', N'Regulatory', N'Python', N'Person,Company', 24, 120, 2, 1, N'{}', 0, @now, @now),
    ('50000000-0000-4000-8000-000000000071', N'WBDEBARRED', N'Banco Mundial - Firmas inhabilitadas',
        N'Desactivada: la API de debarred firms exige una clave (responde 401 sin ella).',
        N'INT', N'Sanctions', N'Python', N'Company', 24, 120, 2, 1, N'{}', 0, @now, @now),
    ('50000000-0000-4000-8000-000000000072', N'IAREGALOS', N'Instituto Anticorrupcion - Registro de regalos',
        N'Desactivada: sin acceso publico verificable.',
        N'INT', N'Regulatory', N'Python', N'Person', 24, 120, 2, 1, N'{}', 0, @now, @now),
    ('50000000-0000-4000-8000-000000000073', N'IAVIAJES', N'Instituto Anticorrupcion - Registro de viajes',
        N'Desactivada: sin acceso publico verificable.',
        N'INT', N'Regulatory', N'Python', N'Person', 24, 120, 2, 1, N'{}', 0, @now, @now);
GO

UPDATE radar.sources SET is_active = 0, updated_at = SYSDATETIMEOFFSET() WHERE code = N'ONUNC' AND is_active = 1;
UPDATE radar.sources SET is_active = 0, updated_at = SYSDATETIMEOFFSET() WHERE code = N'GAFI' AND is_active = 1;
UPDATE radar.sources SET is_active = 0, updated_at = SYSDATETIMEOFFSET() WHERE code = N'OTORONGO' AND is_active = 1;
UPDATE radar.sources SET is_active = 0, updated_at = SYSDATETIMEOFFSET() WHERE code = N'MINJUSLJ' AND is_active = 1;
UPDATE radar.sources SET is_active = 0, updated_at = SYSDATETIMEOFFSET() WHERE code = N'FTO' AND is_active = 1;
UPDATE radar.sources SET is_active = 0, updated_at = SYSDATETIMEOFFSET() WHERE code = N'FTODELIST' AND is_active = 1;
UPDATE radar.sources SET is_active = 0, updated_at = SYSDATETIMEOFFSET() WHERE code = N'TEL' AND is_active = 1;
UPDATE radar.sources SET is_active = 0, updated_at = SYSDATETIMEOFFSET() WHERE code = N'DIE' AND is_active = 1;
UPDATE radar.sources SET is_active = 0, updated_at = SYSDATETIMEOFFSET() WHERE code = N'FINRA' AND is_active = 1;
UPDATE radar.sources SET is_active = 0, updated_at = SYSDATETIMEOFFSET() WHERE code = N'PCAOB' AND is_active = 1;
UPDATE radar.sources SET is_active = 0, updated_at = SYSDATETIMEOFFSET() WHERE code = N'DEA' AND is_active = 1;
UPDATE radar.sources SET is_active = 0, updated_at = SYSDATETIMEOFFSET() WHERE code = N'FCPA' AND is_active = 1;
UPDATE radar.sources SET is_active = 0, updated_at = SYSDATETIMEOFFSET() WHERE code = N'SECENF' AND is_active = 1;
UPDATE radar.sources SET is_active = 0, updated_at = SYSDATETIMEOFFSET() WHERE code = N'PACO' AND is_active = 1;
UPDATE radar.sources SET is_active = 0, updated_at = SYSDATETIMEOFFSET() WHERE code = N'DIAN' AND is_active = 1;
UPDATE radar.sources SET is_active = 0, updated_at = SYSDATETIMEOFFSET() WHERE code = N'SUPERSOC' AND is_active = 1;
UPDATE radar.sources SET is_active = 0, updated_at = SYSDATETIMEOFFSET() WHERE code = N'SIMEVJD' AND is_active = 1;
UPDATE radar.sources SET is_active = 0, updated_at = SYSDATETIMEOFFSET() WHERE code = N'SIMEVRL' AND is_active = 1;
UPDATE radar.sources SET is_active = 0, updated_at = SYSDATETIMEOFFSET() WHERE code = N'SIMEVAC' AND is_active = 1;
UPDATE radar.sources SET is_active = 0, updated_at = SYSDATETIMEOFFSET() WHERE code = N'SIMEVCO' AND is_active = 1;
UPDATE radar.sources SET is_active = 0, updated_at = SYSDATETIMEOFFSET() WHERE code = N'SIMEVCA' AND is_active = 1;
UPDATE radar.sources SET is_active = 0, updated_at = SYSDATETIMEOFFSET() WHERE code = N'SIGEP' AND is_active = 1;
UPDATE radar.sources SET is_active = 0, updated_at = SYSDATETIMEOFFSET() WHERE code = N'PANAMULTA' AND is_active = 1;
UPDATE radar.sources SET is_active = 0, updated_at = SYSDATETIMEOFFSET() WHERE code = N'PANAINHAB' AND is_active = 1;
UPDATE radar.sources SET is_active = 0, updated_at = SYSDATETIMEOFFSET() WHERE code = N'GACETAPA' AND is_active = 1;
UPDATE radar.sources SET is_active = 0, updated_at = SYSDATETIMEOFFSET() WHERE code = N'GACETABO' AND is_active = 1;
UPDATE radar.sources SET is_active = 0, updated_at = SYSDATETIMEOFFSET() WHERE code = N'RPP' AND is_active = 1;
UPDATE radar.sources SET is_active = 0, updated_at = SYSDATETIMEOFFSET() WHERE code = N'CJRD' AND is_active = 1;
UPDATE radar.sources SET is_active = 0, updated_at = SYSDATETIMEOFFSET() WHERE code = N'SICOPCR' AND is_active = 1;
UPDATE radar.sources SET is_active = 0, updated_at = SYSDATETIMEOFFSET() WHERE code = N'VENDATA' AND is_active = 1;
UPDATE radar.sources SET is_active = 0, updated_at = SYSDATETIMEOFFSET() WHERE code = N'WBDEBARRED' AND is_active = 1;
UPDATE radar.sources SET is_active = 0, updated_at = SYSDATETIMEOFFSET() WHERE code = N'IAREGALOS' AND is_active = 1;
UPDATE radar.sources SET is_active = 0, updated_at = SYSDATETIMEOFFSET() WHERE code = N'IAVIAJES' AND is_active = 1;
