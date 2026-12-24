# Puesta en marcha de los tableros Power BI

Pasos para que los tableros de [ADR 0010](../../adr/0010-tableros-power-bi.md) funcionen de punta a punta: datos en
`reporting.v1_*` → modelo semántico en Power BI → token de incrustación emitido por la API → tablero en el portal
(`/tableros`). Issue: #109.

No escribas en este archivo, en el repositorio ni en los PR identificadores reales (tenant, cliente, aplicación,
workspace, informe, modelo), servidores ni secretos. Van en los secretos del environment de GitHub (`APP_ENV_API`,
`APP_ENV_WEB`) o en el portal de Power BI.

## 1. Estado actual

| Pieza | Estado | Dónde |
| --- | --- | --- |
| Datos para medir el monitoreo (copia por corrida, exclusiones, ventanas) | Hecho | #112, #113, #114 |
| Vistas `reporting.v1_*` (12) y rol `radar_reporting_reader` | Hecho, aplicado en QA | #115, [README](../../../README.md#vistas-de-reporte-power-bi) |
| Maquetas y decisiones de calidad | Hecho | #129, #131, `/radar/maquetas/power-bi/index.html` en QA |
| Capacidad, conectividad, autorización de TI | **Falta** (fase 0 y 1) | — |
| Modelo semántico, RLS, informes, actualización | **Falta** (fase 2) | — |
| Endpoint de token y página `/tableros` | **Falta** (fase 3) | — |

## 2. Arquitectura objetivo

```text
SQL MI (radar) ──reporting.v1_*──► VNet data gateway ──► Modelo semántico (Import, RLS «Cliente»)
                                                              │ actualización programada
Portal /tableros ──GET /api/v1/reports/{report}/embed──► API ──Entra (principal de servicio)──► Power BI REST
     │                                                         GenerateToken con identidad = tenant_id
     └──── powerbi-client (iframe app.powerbi.com) ◄── embedUrl + token (60 min)
```

- **App owns data** (*embed for your customers*): los usuarios no necesitan licencia; el principal de servicio de Radar
  pide el token y fija la identidad efectiva. RLS en el token, nunca en el navegador.
- **Un modelo y dos informes** para todos los clientes, con RLS dinámica por `tenant_id`. No se usan perfiles de
  principal de servicio ni un workspace por cliente mientras haya pocos clientes (ver la sección de seguridad de las
  referencias).
- **Import**, no DirectQuery: la base transaccional no recibe consultas de los usuarios del tablero (ADR 0010).

## 3. Fase 0 — Decisiones (bloquean todo lo demás)

| # | Decisión | Recomendación | Quién decide |
| --- | --- | --- | --- |
| P-1 | Capacidad | **Fabric F** (F8 recomendado; F2 basta para QA). Se puede pausar fuera de horario. Las A1–A3 no admiten VNet data gateway (requiere A4+, F o P). | Jhon + TI/presupuesto |
| P-2 | Conectividad con SQL MI (privada) | **VNet data gateway** (administrado por Microsoft, sin VM). Alternativa barata con A1: *on-premises data gateway* en una VM Windows dentro de la VNet (más operación). | Jhon + redes |
| P-3 | Autorización de TI para enviar datos de clientes al servicio Power BI (región del tenant de Power BI, clasificación de datos) | Pedirla con la lista de vistas y la minimización del README: sin personas naturales, sin documentos, sin URL ni `payload`. | TI / Protección de datos |
| P-4 | Datos personales (WP-31, D-8/D-9) | Mantener `v1` sin personas naturales; ocultar `v1_dim_tenant_user.display_name` con OLS para el rol de cliente hasta que WP-31 lo permita. | Patrick + Protección de datos |
| P-5 | Umbral de «búsqueda reciente» y si las manuales cuentan para el cumplimiento | Parámetros del informe (no código): 30 días y «sí» por defecto. | Negocio |
| P-6 | Evolución del riesgo (`T6`) | Fuera de alcance: necesita guardar el riesgo por búsqueda (otro ADR). | Negocio |
| P-7 | Permiso para ver tableros | Reutilizar `Screenings.Read` (sin rol nuevo en Entra). Si negocio quiere separarlo, crear el rol `Reports.Read` antes de la fase 3. | Jhon |
| P-8 | Frecuencia de actualización | Cada 1 h en horario laboral (máx. 48/día en capacidad). | Negocio |

## 4. Fase 1 — Azure, Entra y Power BI (por entorno: QA primero)

Requiere roles de TI: administrador de Power BI/Fabric, administrador de aplicaciones de Entra y permisos sobre la
suscripción y la VNet de la SQL MI.

### 4.1 Capacidad

1. Crear la capacidad Fabric (P-1) en la misma región que el tenant de Power BI (o la que TI apruebe en P-3).
2. Asignar como administrador de la capacidad a un grupo de Entra de EY (no a personas).

### 4.2 Identidad del servicio (Entra)

1. Registrar una aplicación por entorno, p. ej. `radar-powerbi-qa`. Sin URI de redirección.
2. Credencial: **certificado** (preferido) o secreto con vencimiento ≤ 6 meses y recordatorio de rotación.
3. **No** asignar permisos de API de Power BI en Entra: el acceso se concede por workspace.
4. Crear el grupo de seguridad `radar-powerbi-service-principals` y añadir el principal de servicio.

### 4.3 Configuración del tenant de Power BI (portal de administración)

1. *Developer settings* → **Service principals can use Fabric APIs** (antes *Allow service principals to use Power BI
   APIs*): habilitado **solo** para el grupo `radar-powerbi-service-principals`.
2. *Developer settings* → **Embed content in apps**: habilitado (al menos para el grupo anterior y los autores).

### 4.4 Workspace

1. Crear el workspace `Radar QA` (luego `Radar PROD`) y asignarlo a la capacidad.
2. Acceso: principal de servicio como **Member**; autores del informe como **Contributor**; nadie más.

### 4.5 Red: VNet data gateway

1. En la suscripción de la VNet: registrar el proveedor `Microsoft.PowerPlatform`.
2. Crear una subred dedicada en la VNet de la SQL MI (o en una VNet emparejada) y delegarla a
   `Microsoft.PowerPlatform/vnetaccesslinks`. No compartirla con otros recursos.
3. NSG: permitir salida de esa subred hacia la subred de la SQL MI por TCP 1433 (y 11000–11999 si la conexión de la
   SQL MI usa *Redirect*).
4. En Power BI → *Manage connections and gateways* → *Virtual network data gateways* → crear el gateway en esa subred,
   en la capacidad del paso 4.1.

### 4.6 Base de datos (ejecutar como administrador Entra de la SQL MI, base `radar`)

```sql
-- 1. Las vistas existen (12) y el rol también.
SELECT COUNT(*) AS vistas FROM sys.views WHERE schema_id = SCHEMA_ID('reporting');      -- 12
SELECT name FROM sys.database_principals WHERE name = 'radar_reporting_reader';

-- 2. Usuario para el principal de servicio (nombre visible de la app registrada en 4.2).
CREATE USER [radar-powerbi-qa] FROM EXTERNAL PROVIDER;
ALTER ROLE radar_reporting_reader ADD MEMBER [radar-powerbi-qa];

-- 3. Comprobación: lee reporting y NO lee radar.
EXECUTE AS USER = 'radar-powerbi-qa';
SELECT TOP (1) tenant_id FROM reporting.v1_dim_tenant;    -- funciona
SELECT TOP (1) id FROM radar.tenants;                     -- debe fallar (permiso denegado)
REVERT;
```

No le des `db_datareader` ni otro rol: el contrato es solo el esquema `reporting`.

### 4.7 Salida de red de la API

El contenedor `radar-service-api-qa` debe poder salir por HTTPS (443) a `login.microsoftonline.com` y
`api.powerbi.com`. Comprobar con TI si la VM o la red tiene proxy o lista de salida.

## 5. Fase 2 — Modelo semántico e informes

### 5.1 Proyecto

1. Power BI Desktop, formato **PBIP** (texto, versionable). Guardarlo en `reporting/power-bi/` del repositorio, sin
   identificadores ni servidores (ver 5.2).
2. Desarrollar contra la base local: `./scripts/radar.ps1` levanta SQL Server en `localhost,1443` con las migraciones,
   incluidas las vistas. Cargar datos con búsquedas y corridas de monitoreo de prueba desde el portal local.

### 5.2 Origen de datos

1. Parámetros de Power Query: `RadarServer` y `RadarDatabase` (local: `localhost,1443` / `radar`). Tras publicar se
   cambian en el servicio; nunca se escriben en el PBIP los de QA o PROD.
2. Conector SQL Server, modo **Import**, solo las 12 vistas `reporting.v1_*`. Nada de `radar.*` ni SQL nativo.

### 5.3 Modelo (estrella)

Claves compuestas en Power Query para las dimensiones que dependen del cliente:
`tenant_application_key = tenant_id & "|" & application_id` y `tenant_user_key = tenant_id & "|" & user_id`
(y las mismas columnas en `v1_fact_screenings` a partir de `requester_application_id` / `requester_user_id`).

| Desde (1) | Hacia (*) | Columna |
| --- | --- | --- |
| `v1_dim_supplier` | `v1_fact_screenings`, `v1_fact_source_results`, `v1_fact_findings`, `v1_fact_monitoring_coverage` | `supplier_id` |
| `v1_dim_source` | `v1_fact_source_results`, `v1_fact_findings` | `source_id` |
| `v1_dim_schedule` | `v1_fact_monitoring_runs`, `v1_fact_monitoring_windows` | `schedule_id` |
| `v1_dim_application` | `v1_fact_screenings` | `tenant_application_key` |
| `v1_dim_tenant_user` | `v1_fact_screenings` | `tenant_user_key` |
| `v1_dim_tenant` | `v1_dim_supplier`, `v1_dim_schedule`, `v1_dim_application`, `v1_dim_tenant_user` | `tenant_id` |
| `Fecha` (tabla DAX `CALENDAR`) | `v1_fact_screenings[requested_date]`, `v1_fact_monitoring_windows[due_date]`, `v1_fact_monitoring_runs[started_date]` | fecha sin hora, derivada en Power Query |

- Filtro en una sola dirección; no relacionar hechos entre sí.
- Confirmar la zona horaria de las marcas de tiempo y convertirlas a la del cliente en Power Query si negocio lo pide.
- Medidas para `T0`–`T5` y `U0`–`U5` según las notas de fuente de las maquetas (`data-visual`). Parámetros *what-if*:
  «Umbral de búsqueda reciente (días)» y «Contar búsquedas manuales» (P-5).

### 5.4 Seguridad

1. Rol RLS **`Cliente`**: en **cada** tabla que tiene `tenant_id` (las 11 salvo `v1_dim_source`), el filtro DAX
   `[tenant_id] = USERNAME()`. Así no depende de la propagación por relaciones.
2. OLS en el rol `Cliente`: ocultar `v1_dim_tenant_user[display_name]` (P-4).
3. Probar en Desktop con *View as* → rol `Cliente` + *Other user* = un `tenant_id` local: solo se ven sus datos.

### 5.5 Informes

1. «Terceros y coincidencias» (`T0`–`T5`) y «Uso y periodicidad» (`U0`–`U5`), siguiendo `terceros.html` y `uso.html`.
   `U4` (ventanas ejecutadas vs. esperadas) en una página aparte «Operación»: el portal la oculta al rol `Client`.
2. Sin panel de filtros con `tenant_id`; los parámetros de 5.3 quedan como segmentadores.

### 5.6 Publicación en el servicio (QA)

1. Publicar en `Radar QA`. Cambiar `RadarServer`/`RadarDatabase` a los de QA.
2. Modelo → *Gateway and cloud connections*: crear la conexión en el VNet data gateway (SQL MI, base `radar`)
   con autenticación **principal de servicio** (`radar-powerbi-qa`). Evitar OAuth2 de usuario: el gateway no renueva esos
   tokens.
3. Actualizar ahora y comprobar que termina sin error. Programar la actualización (P-8) y avisos de fallo al grupo de
   operación.
4. Anotar el id del workspace, de los dos informes y del modelo: van a los secretos de la fase 3.

## 6. Fase 3 — Código (PRs pequeños, en oscuro)

Todo detrás de `Radar:PowerBi:Enabled` (por defecto `false`) y `RADAR_SHOW_REPORTS` (por defecto `false`), como
`RADAR_SHOW_EVIDENCE_AND_FOLLOW_UP`. Cada PR deja `main` desplegable.

### PR A — API: token de incrustación (`feat(api): ...`, Refs #109)

- Opciones `PowerBiOptions` (sección `Radar:PowerBi`): `Enabled`, `TenantId`, `ClientId`, `ClientCertificatePath` o
  `ClientSecret`, `WorkspaceId`, `DatasetId`, `Reports:Terceros`, `Reports:Uso`, `TokenLifetimeMinutes` (60). Validación
  al arrancar solo si `Enabled`.
- `GET /api/v1/reports/{report}/embed` (`report` = `terceros` | `uso`), `[TenantScoped]`,
  `[Authorize(Policy = RadarPolicies.ReadScreenings)]` (P-7). Respuesta: `reportId`, `embedUrl`, `token`, `expiresAt`.
  Con `Enabled = false`: 404 con `code` estable (`REPORTS_DISABLED`).
- Implementación con `HttpClient` y `Azure.Identity` (ya referenciado), sin SDK nuevo:
  1. Token de Entra para el ámbito `https://analysis.windows.net/powerbi/api/.default` (credencial del principal de
     servicio; cacheado hasta su vencimiento).
  2. `GET https://api.powerbi.com/v1.0/myorg/groups/{WorkspaceId}/reports/{reportId}` → `embedUrl` (cacheable).
  3. `POST https://api.powerbi.com/v1.0/myorg/GenerateToken` con
     `datasets: [{ id: DatasetId }]`, `reports: [{ id: reportId }]`,
     `identities: [{ username: <tenant_id del contexto>, roles: ["Cliente"], datasets: [DatasetId] }]`,
     `lifetimeInMinutes`.
- Reglas: el `tenant_id` sale **solo** del contexto de cliente que `RequestContextFilter` resuelve en los endpoints
  `[TenantScoped]` (`X-Radar-Tenant`), nunca de la consulta ni del cuerpo; la identidad efectiva va siempre. Igual que
  el resto del portal: un usuario `Client` solo puede pedir sus clientes; el personal EY, cualquier cliente de la
  aplicación elegida (el aislamiento por aplicación espera D-3).
- Pruebas primero (xUnit con `HttpMessageHandler` falso): la identidad es el cliente del contexto; un `Client` que pide
  otro cliente recibe 403 (`TenantNotAllowed`); deshabilitado → 404; error de Power BI → problem details sin filtrar
  detalles. Las pruebas de arquitectura deben seguir verdes.
- README (endpoint y variables) y CHANGELOG.

### PR B — Portal: página `/tableros` (`feat(web): ...`, Refs #109)

- Dependencia `powerbi-client` (Microsoft, MIT): `pnpm add powerbi-client`. Ruta cargada en diferido para no crecer el
  bundle inicial (ya está sobre el presupuesto).
- `config.json`: `showReports` desde `RADAR_SHOW_REPORTS` (mismo mecanismo que `showEvidenceAndFollowUp`). Con `false`
  no hay menú ni ruta.
- Páginas: portada (`index.html`), «Terceros y coincidencias» y «Uso y periodicidad», con los estados `S1`–`S7` de
  `estados.html`. El selector de cliente es el del portal; al cambiarlo se pide un token nuevo.
- Configuración de `powerbi-client`: `tokenType: Embed`, `filterPaneEnabled: false`; para `Client`, página «Operación»
  oculta y `navContentPaneEnabled: false`.
- Renovar el token 5 min antes de `expiresAt` con `report.setAccessToken(...)`; si falla, estado `S5` (token).
- CSP en `web/security-headers.conf`: añadir `https://app.powerbi.com` a `frame-src` (y lo que reporte la consola al
  probar, nada con comodines amplios).
- Pruebas: componente con el cliente de Power BI simulado (estados, renovación, ocultar «Operación» a `Client`); axe sin
  errores.

### PR C — Encender en QA y quitar las maquetas públicas

- Tras validar la fase 4: retirar `web/public/maquetas/` si ya no se necesita (hoy es pública sin SSO).

## 7. Fase 4 — Encender en QA y verificar

1. Secretos del environment `qa` de GitHub, añadidos a lo que ya tienen:
   - `APP_ENV_API`: `Radar__PowerBi__Enabled=true`, `Radar__PowerBi__TenantId`, `Radar__PowerBi__ClientId`, la
     credencial, `Radar__PowerBi__WorkspaceId`, `Radar__PowerBi__DatasetId`, `Radar__PowerBi__Reports__Terceros`,
     `Radar__PowerBi__Reports__Uso`.
   - `APP_ENV_WEB`: `RADAR_SHOW_REPORTS=true`.
2. Volver a desplegar API y web (los secretos se leen solo al desplegar): workflow `deploy.yml` manual o un merge.
3. Comprobar:
   - [ ] Usuario `Client` del cliente A ve solo datos de A; con un usuario de B, solo B (dos clientes con datos).
   - [ ] Usuario EY cambia de cliente y el tablero cambia; un `Client` que fuerza otro `X-Radar-Tenant` → 403.
   - [ ] La página «Operación» no aparece para `Client`.
   - [ ] Ningún nombre de persona natural ni `display_name` de usuarios para `Client`.
   - [ ] Con la pestaña abierta más de 60 min el tablero sigue funcionando (renovación del token).
   - [ ] Consola del navegador sin errores de CSP.
   - [ ] La actualización programada termina bien y «Datos actualizados al …» coincide.
   - [ ] Con `Enabled=false` / `RADAR_SHOW_REPORTS=false` todo vuelve a estar oculto (reversión).
4. Marcar #109 y la matriz de `docs/audit/backlog.md`.

## 8. Fase 5 — Producción

Repetir las fases 1, 2.6 y 4 con `radar-powerbi-prod`, el workspace `Radar PROD` y su capacidad (o la misma, si TI lo
acepta). Promover el informe con *deployment pipelines* de Power BI (QA → PROD) cambiando los parámetros de origen.
Cuando lleve un ciclo estable, eliminar los interruptores `Enabled`/`RADAR_SHOW_REPORTS` (regla de trunk-based).

## 9. Responsables sugeridos

| Fase | Responsable |
| --- | --- |
| 0 Decisiones | Jhon (P-1, P-2, P-7), TI/Protección de datos (P-3, P-4), negocio (P-5, P-6, P-8) |
| 1 Azure/Entra/Power BI | Jhon con TI |
| 2 Modelo e informes | Jhon (#109) |
| 3 PR A y PR B | Patrick (API y portal) o Jhon, coordinado en #109 |
| 4–5 Activación | Jhon |

## 10. Referencias

- Microsoft Learn: [Embed for your customers](https://learn.microsoft.com/power-bi/developer/embedded/embed-sample-for-customers),
  [Security in Power BI embedded analytics](https://learn.microsoft.com/power-bi/developer/embedded/embedded-row-level-security),
  [RLS con embed tokens](https://learn.microsoft.com/power-bi/developer/embedded/cloud-rls),
  [Embed with a service principal](https://learn.microsoft.com/power-bi/developer/embedded/embed-service-principal),
  [VNet data gateway](https://learn.microsoft.com/data-integration/vnet/overview) (SKU: A4+, F o P),
  [Fuentes admitidas por el VNet gateway](https://learn.microsoft.com/data-integration/vnet/use-data-gateways-sources-power-bi) (incluye Azure SQL Managed Instance).
- Repositorio: [ADR 0010](../../adr/0010-tableros-power-bi.md), [README — Vistas de reporte](../../../README.md#vistas-de-reporte-power-bi),
  [maquetas](README.md), `tests/Radar.IntegrationTests/Reporting/ReportingContractTests.cs` (columnas exactas de `v1`).
