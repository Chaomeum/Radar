# Seguridad de la información e integraciones

Cómo se protege hoy la información en Radar, cómo se integra una aplicación externa como iHub AI y cómo funciona el
mapeo de alias del tipo de sujeto. Estado de `main` a 2026-12-16.

## 1. Mapa de confianza

```mermaid
flowchart LR
    subgraph Internet
        U["Persona<br/>navegador"]
        I["iHub AI<br/>u otra aplicación"]
        WH["Webhook de la aplicación"]
    end
    subgraph Borde["Borde: nginx (portal)"]
        N["límite por cliente o IP<br/>30 r/s, ráfaga 60<br/>HSTS, CSP, X-Frame-Options"]
    end
    subgraph Radar["Radar (red privada)"]
        A["Radar.Api<br/>autenticación, autorización,<br/>cliente, alias, validación"]
        K[["Kafka"]]
        W["Workers"]
        S[("SQL Server")]
        B[("Blob privado")]
    end
    E["Entra ID"]
    F["Fuentes públicas"]
    AI["Azure AI Foundry<br/>opcional"]

    U -- "Bearer (MSAL + PKCE)" --> N --> A
    I -- "X-Api-Key o Bearer<br/>+ X-Radar-Tenant" --> A
    A -. "valida token" .-> E
    A --> S
    A --> K --> W
    W -- "SafeWebFetcher<br/>solo IP públicas" --> F
    W -. "Entra ID, store=false" .-> AI
    W --> B
    A -- "HMAC-SHA256, solo IP públicas,<br/>sin redirecciones ni proxy" --> WH
```

Límites de confianza:

1. Todo lo que entra por HTTP pasa por autenticación, autorización y resolución del cliente.
2. Los workers no tocan la base y solo reciben lo que publica la API.
3. Toda salida hacia una URL que no controla Radar (artículos, webhooks) valida que la IP resuelta sea pública
   (`PublicAddressPolicy.cs:5-30`, `SafeWebFetcher.cs:221`, `WebhookConnector.cs:8-44`).

## 2. Autenticación

| Quién | Mecanismo | Detalle |
| --- | --- | --- |
| Personas (portal) | Entra ID, flujo de código con PKCE (MSAL) | `auth.service.ts:16-219`. La API asigna los roles del portal (`Admin`, `Operator`, `Client`) solo a usuarios invitados y activos (`PortalUserClaimsTransformation.cs:33-63`). |
| Aplicaciones con Entra ID | Token de aplicación (Bearer) | Los roles y el `azp`/`appid` del token identifican la aplicación. |
| Aplicaciones con clave (iHub) | `X-Api-Key: rdr_{id}_{secreto}` | [ADR 0013](../adr/0013-claves-de-api-por-aplicacion.md). Detrás de `Radar:ApiKeys:Enabled` (apagado por defecto). |
| Local | Manejador de Development | Solo en `Development`. Fuera de él, si `Jwt:Enabled` no está activo, la API **no arranca** (`RadarApiConfiguration.cs:110-130`). |

Claves de API:

- **Secreto.** 256 bits aleatorios. Radar solo guarda el SHA-256 y compara en tiempo constante
  (`ApiKeyAuthenticationHandler.cs:29-64`). La clave se muestra una vez, con `Cache-Control: no-store`.
- **Vencimiento y rotación.** Vencimiento obligatorio: 180 días por defecto, 365 como máximo. Como mucho dos claves
  activas por aplicación, para rotar sin corte. La revocación aplica en la petición siguiente
  (`ApiKeyAdministration.cs:13-120`).
- **Roles.** Solo `Screenings.Create`, `Screenings.Read` y `Sources.Select`. Una clave nunca administra.
- **Cerrada por defecto.** Un endpoint solo acepta claves si lleva `[ApiKeyAccess]`, y una prueba de arquitectura
  lista los abiertos. Con una clave, las lecturas se filtran también por aplicación.
- **Ambigüedad y fallos.** Enviar `X-Api-Key` y `Authorization` a la vez da 401. Todo fallo responde el mismo 401 y
  suma a `radar.auth.api_key.failures`.

## 3. Autorización y aislamiento por cliente

```mermaid
sequenceDiagram
    autonumber
    participant C as Cliente HTTP
    participant AuthN as Esquema de autenticación
    participant Pol as Política RadarPolicies
    participant Ctx as RequestContextFilter [TenantScoped]
    participant EF as RadarDbContext

    C->>AuthN: Petición con Bearer o X-Api-Key
    AuthN-->>Pol: Principal con roles y aplicación
    Pol->>Pol: ¿Rol que exige la acción? (si no, 403)
    Pol->>Ctx: ¿Clave de API sin [ApiKeyAccess]? → 403
    Ctx->>Ctx: X-Radar-Tenant validado contra application_tenants<br/>(o el único cliente vinculado, o los del usuario Client)
    Ctx->>EF: RequestContext.TenantId
    EF->>EF: Filtro global: tenant_id = cliente resuelto
    EF-->>C: Solo datos del cliente
```

- **Políticas** (`RadarPolicies.cs:8-29`):

  | Política | Qué permite |
  | --- | --- |
  | `CreateScreenings` | Crear búsquedas |
  | `ReadScreenings` | Leer búsquedas, resultados y evidencias |
  | `SelectSources` | Elegir las fuentes del cliente |
  | `ManageSources` | Administrar el catálogo |
  | `ManageTenants` | Clientes, aplicaciones, claves y alias; actuar por cualquier cliente |
  | `ReadCatalog` | Cualquier rol de Radar |

  Las pruebas de arquitectura exigen que toda acción tenga `[Authorize]` con una de estas políticas, que no haya
  `[AllowAnonymous]` y que los controladores que no son de administración sean `[TenantScoped]`
  (`EndpointTests.cs:15-96`).
- **Roles del portal** (`PortalRoles.cs:18-25`): `Admin` tiene todos los roles; `Operator`, crear, leer y elegir
  fuentes; `Client`, crear y leer.
- **Aislamiento.** Toda tabla de datos de búsqueda lleva `tenant_id`, y EF Core aplica un filtro global por cliente
  (`RadarDbContext.cs:273-325`). Los procesos en segundo plano lo omiten de forma explícita donde hace falta. Las
  evidencias en Blob van por carpeta de cliente, y la API comprueba la carpeta antes de servirlas
  (`EvidencesController.cs:27-56`).

## 4. Integración de una aplicación (iHub AI)

```mermaid
sequenceDiagram
    autonumber
    participant Admin as Administrador EY
    participant API as Radar.Api
    participant IH as iHub AI
    participant KV as Key Vault de iHub

    Admin->>API: POST /admin/applications/{code}/api-keys (Entra ID, ManageTenants)
    API-->>Admin: rdr_… (una sola vez)
    Admin->>KV: Guarda la clave (credentialRef)
    Admin->>API: Vincula la aplicación a sus clientes y fija webhookUrl
    IH->>API: POST /api/v1/screenings<br/>X-Api-Key, X-Radar-Tenant, Idempotency-Key<br/>{ subject: { type: "Persona Jurídica", … } }
    API-->>IH: 201 (o 200 repetición idempotente, 409 cuerpo distinto, 429 Retry-After)
    API-->>IH: POST webhookUrl screening.completed<br/>X-Radar-Signature: sha256=…, X-Radar-Timestamp
    IH->>IH: Verifica HMAC y antigüedad del timestamp
    IH->>API: GET /api/v1/screenings/{id}/results y /evidences/{id}/content
```

- **Contrato.** Las rutas están versionadas (`/api/v1`) y no se renombran (D-7). OpenAPI y el esquema JSON del webhook
  (`contracts/webhooks/screening-event.v1.schema.json`) se validan en las pruebas. Los cambios son aditivos y llevan
  espejos en TS y Python.
- **Idempotencia.** `Idempotency-Key` vale por aplicación y cliente durante 24 h. La misma clave con el mismo cuerpo
  repite la respuesta; con otro cuerpo, 409.
- **Límites de ritmo.** nginx limita a 30 r/s con ráfaga de 60 (`web/nginx.conf.template:7-40`). La API limita la
  creación a 60 por minuto por cliente con `Radar:RateLimiting:Enabled`. El contador vive en la memoria de cada
  instancia.
- **Webhooks** (`WebhookSigner.cs`, `WebhookDispatcher.cs`, `WebhookRetryPolicy.cs`):
  - **Firma.** HMAC-SHA256 sobre timestamp y cuerpo. Durante una rotación firma con el secreto actual y el anterior
    ([runbook](../runbooks/webhook-secret-rotation.md)).
  - **Reintentos.** Con espera y *jitter*, respetando `Retry-After`. 410 es definitivo, y los intentos tienen tope.
  - **SSRF.** Solo IP públicas, conectando a la IP ya validada, sin proxy ni redirecciones.
  - **Secretos.** Vienen del entorno y no se guardan en la base.

## 5. Mapeo de alias del tipo de sujeto

Problema: Radar solo entiende `Company` y `Person`, pero cada integrador envía su propio vocabulario (`Persona Natural`,
`PERSONA_JURIDICA`…). Solución, de #207 y #208: una **lista global de alias**, administrada por EY, que se traduce
**solo en el borde**, al leer el cuerpo de la petición.

```mermaid
sequenceDiagram
    autonumber
    actor Admin as Administrador EY (portal)
    participant API as Radar.Api
    participant DB as radar.subject_type_aliases
    participant Snap as SubjectTypeAliasSnapshot (memoria)
    participant Conv as SubjectTypeJsonConverter
    participant IH as iHub AI

    Admin->>API: POST /api/v1/admin/subject-type-aliases { alias: "Persona Jurídica", type: "Company" }
    API->>API: Normaliza → "personajuridica". ¿Reservado o repetido? (400 / 409)
    API->>DB: INSERT (índice único sobre normalized_alias)
    API->>Snap: Recarga inmediata en esta instancia
    Note over Snap: Las demás instancias recargan cada 60 s
    IH->>API: POST /screenings { subject: { type: "persona_juridica" } }
    API->>Conv: Deserializar el cuerpo
    Conv->>Snap: ¿"personajuridica"?
    Snap-->>Conv: Company
    Conv-->>API: SubjectType.Company
    Note over API: Servicios, base, Kafka, webhooks y respuestas<br/>solo ven Company o Person
    API-->>IH: 201 … "type": "Company"
```

- **Normalización** (`SubjectTypeAliasNormalizer.cs:7-26`): descompone Unicode, quita diacríticos, pasa a minúsculas y
  deja solo letras y dígitos. `Persona Jurídica`, `PERSONA_JURIDICA`, `persona-juridica` y `PersonaJuridica` son el
  mismo alias.
- **Reglas** (`SubjectTypeAliasAdministration.cs:91-121`):
  - `Company` y `Person` se aceptan siempre y no se pueden registrar como alias.
  - Un alias tiene como máximo 100 caracteres y al menos una letra o un dígito.
  - Dos alias con la misma forma normalizada dan 409, y el detalle nombra el alias que ya la cubre.
- **Datos.** La tabla global es `radar.subject_type_aliases`, sin `tenant_id`, con restricción a `Company`/`Person`
  (`V20270101100000__subject_type_aliases.sql`). Empieza vacía: así, el comportamiento es idéntico al anterior y no hace
  falta interruptor.
- **Acceso.** `GET`, `POST`, `PUT` y `DELETE /api/v1/admin/subject-type-aliases` exigen `ManageTenants`: solo EY con
  Entra ID. Una clave de API no puede administrar alias.
- **Por qué en el borde.** Ningún otro módulo cambia: la búsqueda, el cotejo, la reutilización (`SubjectKey`), los
  tableros y los webhooks siguen con los dos valores canónicos.
- **Límites.**
  - La importación de Excel de proveedores no traduce alias (`SupplierRules.cs:107-113`).
  - Los filtros `PersonTypes` del monitoreo leen el enum directamente (`MonitoringScope.cs:98-103`).
  - La lista es global, no por aplicación: si dos integradores usan el mismo término con significados distintos, gana
    el primero que se registró.

## 6. Protección de datos

| Tema | Hoy | Referencia |
| --- | --- | --- |
| Evidencias | Contenedor privado de Blob. Se suben con hash SHA-256 y se descargan como adjunto con `nosniff` y CSP `sandbox`. | `BlobEvidenceStore.cs:11-64`, `EvidencesController.cs:54-55` |
| Credenciales de Azure | `DefaultAzureCredential` para Blob y Foundry (identidad administrada en el despliegue) | `BlobEvidenceStore.cs`, `FoundryRiskClassifier.cs` |
| Base de datos | Cadena de conexión por configuración del entorno | `RadarApiConfiguration.cs:199-201` |
| Secretos | Variables de entorno y secretos de entorno de GitHub. Ninguno en el repositorio (TruffleHog en CI). | `.github/workflows/security.yml` |
| Datos enviados a IA | Solo con Foundry encendido: el sujeto, el título, el medio, la fecha, la URL y los fragmentos que lo mencionan. `store = false`. | `FoundryRiskClassifier.cs:172-267` |
| Registros | El detalle de las llamadas a fuentes guarda solo el host, enmascara correos y se trunca a 300 caracteres. Las claves de API se registran por `key_id`. | `SourceCallRedactor.cs:12-29` |
| Retención | Las `Idempotency-Key` se liberan a las 24 h, el registro de llamadas se purga a los 30 días y el outbox publicado a los 7. | `MaintenanceOptions.cs:31-35`, `OutboxOptions.cs:65` |
| Cabeceras del portal | HSTS, CSP (`script-src 'self'`, `frame-ancestors`), `X-Frame-Options` (`DENY` salvo los tableros), `nosniff`, `Referrer-Policy` y `Permissions-Policy` en todas las respuestas de nginx | `web/security-headers.conf`, `nginx.conf.template:9-20` |
| Cadena de suministro y código | Revisión de dependencias, TruffleHog, Trivy (bloqueante en la liberación) y CodeQL (configuración por defecto de GitHub, no en `.github/workflows`) | `security.yml`, `ci.yml`, `cd.yml` |
| Datos personales entre clientes | No se comparten. Compartir requiere una referencia escrita de Legal, retención y supresión. | [ADR 0012](../adr/0012-reutilizacion-de-resultados.md#7-datos-personales-condición-previa-para-producción) |

## 7. Brechas abiertas

| # | Brecha | Riesgo | Propuesta |
| --- | --- | --- | --- |
| 1 | Al arrancar, la API escribe en sus registros la cadena de conexión con el host SQL y el ID de la identidad administrada. El origen es el paquete chasis. | Exposición de valores internos en los registros | Pedir el arreglo en el chasis |
| 2 | No hay retención ni supresión de screenings, resultados y evidencias por sujeto | RGPD y ley peruana de datos personales: derecho de supresión y minimización | ADR de retención con Legal: plazo por tipo de dato y supresión por `SubjectKey` auditada |
| 3 | Auditoría parcial. Solo los cambios de fuentes y el ciclo de vida de las claves registran quién y cuándo; los alias, los clientes y las aplicaciones no. | Trazabilidad de la administración (SE:05) | Registro de auditoría genérico para `admin/*` |
| 4 | Si se configura CORS, acepta cualquier método y cabecera | Superficie mayor que la necesaria | Restringir a los métodos y cabeceras del contrato |
| 5 | Los secretos de webhook vienen del entorno, no de Key Vault | La rotación depende de un despliegue | Key Vault con referencia por aplicación |
| 6 | El límite de creación es por instancia | Con N instancias, el límite efectivo es N veces el configurado | Aceptable con una sola VM; reevaluar con el paso 6 del ADR 0011 |
| 7 | El README incluye el endpoint real de Foundry en los ejemplos de configuración | Contradice la regla de no publicar valores internos | Sustituirlo por un marcador |
