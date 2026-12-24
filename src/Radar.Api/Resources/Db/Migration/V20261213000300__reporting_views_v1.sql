-- Contrato de lectura para los tableros de Power BI (ADR 0010, decisiones 2 y 3). Power BI no lee las tablas de radar: lee las vistas reporting.v1_*.
-- Reglas del contrato:
--  * Versionado: un cambio incompatible crea vistas v2_* y conserva las v1_*. Las columnas de v1 no se renombran ni se quitan.
--  * Modelo en estrella: dimensiones (v1_dim_*) y hechos (v1_fact_*). Toda vista de cliente lleva tenant_id (la seguridad por fila de Power BI filtra por esa columna).
--  * Minimizacion: sin datos de personas naturales (un tercero Person no expone nombre), sin documentos (tax_id), sin correos, sin nombres coincidentes,
--    descripciones, URL, resumenes ni payload. Las coincidencias son conteos y categorias. v1_dim_tenant_user.display_name es dato personal pendiente de WP-31.
--  * Acceso: el rol radar_reporting_reader solo puede leer el esquema reporting; las vistas leen radar por encadenamiento de propiedad (mismo duenio de esquema).
--  * La dimension de fechas se construye en el modelo de Power BI.
--  * La evolucion del riesgo en el tiempo no se expone todavia (requiere guardar el riesgo por busqueda).
-- Solicitante de una busqueda (v1_fact_screenings): requested_by guarda el correo en minusculas del usuario del portal o, si no hay usuario, el codigo de la aplicacion
-- (RequestContext.ActorOrApplication). requester_type = User cuando requested_by es el correo de un usuario de radar.users (requester_user_id = su id);
-- Monitoring cuando el origen es Automatic y no es un usuario (las corridas programadas usan el codigo de la aplicacion); Integration en el resto
-- (requester_application_id = la aplicacion cuyo codigo es requested_by, si existe).
-- El tercero de una busqueda se enlaza por external_reference = 'supplier:{id}' (SupplierScreeningService.ReferenceFor); es NULL si la busqueda no es de un tercero.

-- Re-ejecutable tras un fallo parcial (el migrador no usa transacciones): primero lo que exige permisos (rol, esquema, GRANT), luego las vistas con CREATE OR ALTER.
-- La identidad que migra necesita poder crear roles y otorgar permisos sobre un esquema (por ejemplo db_owner); si no puede, falla antes de crear nada.
IF DATABASE_PRINCIPAL_ID(N'radar_reporting_reader') IS NULL
    CREATE ROLE radar_reporting_reader;
GO

-- El esquema reporting tiene el mismo duenio que radar: el encadenamiento de propiedad solo funciona asi.
IF SCHEMA_ID(N'reporting') IS NULL
BEGIN
    DECLARE @owner SYSNAME = (SELECT USER_NAME(principal_id) FROM sys.schemas WHERE name = N'radar');
    DECLARE @create NVARCHAR(MAX) = N'CREATE SCHEMA reporting AUTHORIZATION ' + QUOTENAME(@owner);
    EXEC (@create);
END
GO

GRANT SELECT ON SCHEMA::reporting TO radar_reporting_reader;
GO

CREATE OR ALTER VIEW reporting.v1_dim_tenant AS
SELECT id AS tenant_id, code, name
FROM radar.tenants;
GO

CREATE OR ALTER VIEW reporting.v1_dim_application AS
SELECT link.tenant_id, application.id AS application_id, application.name
FROM radar.application_tenants AS link
JOIN radar.applications AS application ON application.id = link.application_id;
GO

CREATE OR ALTER VIEW reporting.v1_dim_source AS
SELECT id AS source_id, code, name, category, country
FROM radar.sources;
GO

CREATE OR ALTER VIEW reporting.v1_dim_supplier AS
SELECT
    tenant_id,
    id AS supplier_id,
    CASE WHEN supplier_type = N'Person' THEN NULL ELSE name END AS display_name,
    supplier_type,
    third_party_type,
    sector,
    country,
    status,
    last_risk_level,
    last_screening_status,
    last_screened_at,
    last_match_count,
    created_at
FROM radar.suppliers;
GO

CREATE OR ALTER VIEW reporting.v1_dim_schedule AS
SELECT tenant_id, id AS schedule_id, name, frequency, is_enabled, is_default, deleted_at, next_run_at, created_at
FROM radar.monitoring_schedules;
GO

CREATE OR ALTER VIEW reporting.v1_dim_tenant_user AS
SELECT member.tenant_id, member.user_id, person.display_name, person.role, person.is_active
FROM (
    SELECT tenant_id, user_id FROM radar.portal_user_tenants
    UNION
    SELECT screening.tenant_id, author.id AS user_id
    FROM radar.screening_requests AS screening
    JOIN radar.users AS author ON author.email = screening.requested_by
) AS member
JOIN radar.users AS person ON person.id = member.user_id;
GO

CREATE OR ALTER VIEW reporting.v1_fact_screenings AS
SELECT
    screening.tenant_id,
    screening.id AS screening_id,
    supplier.id AS supplier_id,
    screening.origin,
    CASE
        WHEN author.id IS NOT NULL THEN N'User'
        WHEN screening.origin = N'Automatic' THEN N'Monitoring'
        ELSE N'Integration'
    END AS requester_type,
    author.id AS requester_user_id,
    CASE WHEN author.id IS NULL AND screening.origin <> N'Automatic' THEN application.id END AS requester_application_id,
    screening.status,
    screening.requested_at,
    screening.completed_at
FROM radar.screening_requests AS screening
LEFT JOIN radar.users AS author ON author.email = screening.requested_by
LEFT JOIN radar.applications AS application ON application.code = screening.requested_by
LEFT JOIN radar.suppliers AS supplier
    ON supplier.tenant_id = screening.tenant_id
    AND screening.external_reference LIKE N'supplier:%'
    AND supplier.id = TRY_CONVERT(UNIQUEIDENTIFIER, SUBSTRING(screening.external_reference, 10, 36));
GO

CREATE OR ALTER VIEW reporting.v1_fact_source_results AS
SELECT
    search.tenant_id,
    search.screening_request_id AS screening_id,
    supplier.id AS supplier_id,
    search.source_id,
    result.has_matches,
    result.match_count,
    result.retrieved_at
FROM radar.source_searches AS search
JOIN radar.source_results AS result ON result.id = search.source_result_id
JOIN radar.screening_requests AS screening ON screening.id = search.screening_request_id
LEFT JOIN radar.suppliers AS supplier
    ON supplier.tenant_id = screening.tenant_id
    AND screening.external_reference LIKE N'supplier:%'
    AND supplier.id = TRY_CONVERT(UNIQUEIDENTIFIER, SUBSTRING(screening.external_reference, 10, 36));
GO

CREATE OR ALTER VIEW reporting.v1_fact_findings AS
SELECT
    search.tenant_id,
    finding.id AS finding_id,
    search.screening_request_id AS screening_id,
    supplier.id AS supplier_id,
    finding.source_id,
    finding.finding_type,
    finding.risk_category,
    finding.severity,
    result.retrieved_at
FROM radar.source_searches AS search
JOIN radar.source_results AS result ON result.id = search.source_result_id
JOIN radar.findings AS finding ON finding.source_result_id = result.id
JOIN radar.screening_requests AS screening ON screening.id = search.screening_request_id
LEFT JOIN radar.suppliers AS supplier
    ON supplier.tenant_id = screening.tenant_id
    AND screening.external_reference LIKE N'supplier:%'
    AND supplier.id = TRY_CONVERT(UNIQUEIDENTIFIER, SUBSTRING(screening.external_reference, 10, 36));
GO

CREATE OR ALTER VIEW reporting.v1_fact_monitoring_runs AS
SELECT
    tenant_id,
    id AS run_id,
    schedule_id,
    run_trigger,
    status,
    schedule_frequency,
    scheduled_for,
    started_at,
    completed_at,
    suppliers_total,
    suppliers_new_findings,
    suppliers_changed,
    suppliers_unchanged,
    suppliers_baseline,
    suppliers_failed
FROM radar.monitoring_runs;
GO

-- Una fila por corrida y tercero del alcance: revisado (outcome = change_kind de supplier_changes) o no revisado (outcome = Covered u OverLimit).
CREATE OR ALTER VIEW reporting.v1_fact_monitoring_coverage AS
SELECT
    tenant_id,
    monitoring_run_id AS run_id,
    supplier_id,
    change_kind AS outcome,
    screening_id,
    previous_risk_level,
    risk_level,
    CAST(NULL AS UNIQUEIDENTIFIER) AS covered_by_run_id
FROM radar.supplier_changes
UNION ALL
SELECT
    tenant_id,
    monitoring_run_id AS run_id,
    supplier_id,
    reason AS outcome,
    CAST(NULL AS UNIQUEIDENTIFIER) AS screening_id,
    CAST(NULL AS NVARCHAR(10)) AS previous_risk_level,
    CAST(NULL AS NVARCHAR(10)) AS risk_level,
    covered_by_run_id
FROM radar.monitoring_run_exclusions;
GO

-- Ventanas esperadas de cada programacion: Executed (con su corrida) o Missed. delay_seconds = inicio de la corrida - due_at (NULL si no hubo corrida).
CREATE OR ALTER VIEW reporting.v1_fact_monitoring_windows AS
SELECT
    slot.tenant_id,
    slot.schedule_id,
    slot.due_at,
    slot.frequency,
    slot.status,
    slot.monitoring_run_id AS run_id,
    DATEDIFF_BIG(SECOND, slot.due_at, run.started_at) AS delay_seconds
FROM radar.monitoring_windows AS slot
LEFT JOIN radar.monitoring_runs AS run ON run.id = slot.monitoring_run_id;
GO
