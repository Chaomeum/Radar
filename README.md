# Radar

Servicio de EY Forensic para buscar información adversa y antecedentes de personas y empresas en listas de sanciones,
registros públicos y medios adversos. Recibe un sujeto, lo busca en las fuentes que eligió el cliente, clasifica lo que
encuentra según el Mapeo de Riesgos y devuelve un resultado normalizado, con su nivel de riesgo y sus evidencias.

Radar es agnóstico: no conoce iHub AI, Integrity+ ni ningún otro producto. Cualquier aplicación autorizada lo consume por
una API REST versionada (`/api/v1`, con OpenAPI y Swagger UI) y recibe el aviso de fin por un webhook firmado con HMAC.
Reemplaza al Radar anterior (`ey-org/fv-integrity-radar`), del que solo se tomó la funcionalidad como referencia.

> [!NOTE]
> **Etapa actual: API, worker y portal desplegados en QA; todavía no hay producción.** Las fuentes y su estado están en
> [docs/sources-coverage.md](docs/sources-coverage.md). El estado del proyecto, lo pendiente y las propuestas están en
> [docs/traspaso.md](docs/traspaso.md).

## Conceptos

| Concepto | Qué es |
| --- | --- |
| Cliente (*tenant*) | La organización para la que se hacen las búsquedas. Es dueña de sus datos: búsquedas, resultados, evidencias y caché. |
| Aplicación | El sistema que llama a Radar (por ejemplo, iHub AI o Integrity+). Es el canal: se identifica con su registro de Entra ID, actúa por uno o varios clientes y recibe los webhooks. |
| Fuente | Un origen de información del catálogo: `OFAC`, `ONU`, `SUNAT`, `PJ` o `AM`. |
| Búsqueda (*screening*) | El pedido sobre un sujeto (persona o empresa). Se divide en una búsqueda por fuente. |
| Hallazgo (*finding*) | Un resultado normalizado: categoría de riesgo, severidad, involucramiento, descripción y enlace. |
| Evidencia | El respaldo de cada búsqueda (constancia, captura o página de la nota), guardado en Blob Storage. |

El porqué de este modelo está en el [ADR 0001](docs/adr/0001-tenant-cliente-aplicaciones-canales.md).

## Fuentes

| Código | Fuente | Ámbito | Sujetos | Necesita | Perfil | Caché | Estado |
| --- | --- | --- | --- | --- | --- | --- | --- |
| `OFAC` | Lista SDN de la OFAC, con sus alias | Internacional, sanciones | Persona y empresa | Nombre | `Http` | 24 h | Activa |
| `ONU` | Lista consolidada del Consejo de Seguridad | Internacional, sanciones | Persona y empresa | Nombre | `Http` | 24 h | Activa |
| `UE` | Lista consolidada de sanciones financieras de la Unión Europea | Internacional, sanciones | Persona y empresa | Nombre | `Http` | 24 h | Activa |
| `UK` | UK Sanctions List (reemplazó a la de OFSI) | Internacional, sanciones | Persona y empresa | Nombre | `Http` | 24 h | Activa |
| `BIS` | Denied Persons List de EE. UU. (el tipo se infiere por el nombre) | Internacional, sanciones | Persona y empresa | Nombre | `Http` | 24 h | Activa |
| `FR` | Registro de congelamiento de activos de Francia | Internacional, sanciones | Persona y empresa | Nombre | `Http` | 24 h | Activa |
| `SUNAT` | Consulta RUC | Perú, tributario | Empresa | País `PE` y RUC válido | `Browser` | 168 h | Activa |
| `PJ` | Consulta de Expedientes Judiciales (CEJ) | Perú, judicial | Persona y empresa | País `PE` | `Python` | 72 h | Inactiva |
| `INTERPOL` | Notificaciones rojas de INTERPOL | Internacional, sanciones | Persona | Nombre | `Python` | 24 h | Inactiva |
| `AM` | Medios adversos en Bing Noticias | Internacional, prensa | Persona y empresa | Nombre | `Http` | 72 h | Activa |
| `GOBPE` | gob.pe – Plataforma del Estado Peruano (notas de prensa, resoluciones e informes) | Perú, regulatorio | Persona y empresa | Nombre | `Http` | 24 h | Activa |

- **OFAC y ONU** descargan la lista oficial completa, la reutilizan durante 6 horas y comparan por nombre
  (`name-match-v1`, umbral de 85 sobre 100). La severidad es `High` si coincide el documento o el puntaje llega a 95, y
  `Medium` en los demás casos.
- **SUNAT** abre e-consultaruc en un navegador con ventana (en el contenedor, sobre la pantalla virtual Xvfb; en local
  verás abrirse la ventana), porque Cloudflare frena el navegador sin interfaz desde la VM de QA. Valida el dígito
  verificador del RUC y lee la ficha con `sunat-rules-v1`:

  | Situación del RUC | Severidad |
  | --- | --- |
  | No habido, no hallado o de baja | `High` |
  | Suspendido | `Medium` |
  | Activo y habido | Sin severidad (informativo) |
  | Cualquier otra | `Low` |

- **AM** se explica en [Medios adversos](#medios-adversos).
- **Datos faltantes.** Si falta un dato que la fuente necesita, su búsqueda queda `Skipped` con el motivo
  (`MissingTaxId`, `InvalidTaxId` o `MissingCountry`) y no bloquea a las demás.
- **Fuentes que no aplican.** Si la fuente no aplica al sujeto, por ejemplo SUNAT con una persona o con una empresa de
  otro país, no se crea su búsqueda.
- **Caché por cliente.** Si el mismo cliente vuelve a buscar al mismo sujeto dentro del plazo de caché, la búsqueda sale
  `Completed` con `fromCache: true`, sin consultar la fuente. Es el mismo sujeto si coinciden el tipo, el país, el
  documento y el nombre normalizado. Un resultado parcial (`isPartial: true`, por ejemplo AM con alguna consulta de
  noticias caída) nunca se reutiliza: la siguiente búsqueda consulta la fuente otra vez.
- **Resultado anterior.** Con `Radar:Reuse:PreviousResult:Mode` en `Shadow` u `On` (apagado por defecto), cuando una
  fuente con `previousResultMaxDays` (AM y GOBPE: 365 días) vuelve a consultarse, la solicitud al worker lleva el último
  resultado completo del mismo sujeto y cliente (`previous`), si no pasa de 512 KB. No se adjunta en una consulta nueva
  forzada a mano; sí en la relectura del monitoreo. AM y GOBPE guardan por noticia una clave de clasificación (SHA-256 de
  lo que recibe el clasificador, salvo la fecha, más su versión y la taxonomía enviada). Si la clave coincide con la del
  resultado anterior y el límite de 5 años del hecho no se cruzó entre ambas búsquedas, en `On` se reutiliza esa
  clasificación sin llamar al modelo; en `Shadow` se clasifica igual, se compara y se sirve la nueva. AM también reutiliza
  la dirección resuelta de una noticia de Google cuando su enlace es exactamente el mismo que en el resultado anterior y
  esa resolución funcionó: en `On` sin pedirla otra vez a Google; en `Shadow` se resuelve igual, se compara y se sirve la
  nueva. La métrica `radar.reuse.items` (meter `ForensicHub.Radar.Reuse`, etiquetas `source`, `kind`: `classification` o
  `resolution`, y `outcome`: `reused`, `live` o `mismatch`) lo cuenta. Sin backend de métricas, el worker escribe al
  terminar cada búsqueda con `previous` una línea `Information` (`… reuse (On): classification 2 reused, 1 live, 0
  mismatch; resolution 5 reused, 3 live, 0 mismatch`), visible con `docker logs` y sin datos del sujeto.
- **Forzar una consulta nueva.** `POST /screenings` acepta `"refresh": true` para ignorar la caché y consultar todas las
  fuentes otra vez. El portal lo ofrece como la casilla «Forzar consulta nueva» en Nueva búsqueda y como el botón
  «↻ Volver a consultar» en el detalle de una búsqueda.
## Arquitectura

La visión técnica detallada, con diagramas C4 y de secuencia, está en [docs/arquitectura](docs/arquitectura/README.md).
Cubre la búsqueda y la relevancia, la seguridad y las integraciones, y la extensibilidad y la IA.

```mermaid
flowchart LR
    app["Aplicación consumidora"]
    api["Radar.Api"]
    db[("SQL Server<br/>base radar")]
    kafka[["Kafka"]]
    worker["Radar.Worker<br/>C#: Http y Browser"]
    python["Worker Python<br/>segunda etapa"]
    ext["Fuentes externas"]
    blob[("Blob Storage<br/>evidencias")]
    foundry["Azure AI Foundry<br/>opcional"]

    app -- "REST /api/v1" --> api
    api -- "webhook firmado" --> app
    api --> db
    api -- "radar.search.requested.*" --> kafka
    kafka --> worker
    kafka -.-> python
    worker --> ext
    worker --> blob
    worker -.-> foundry
    worker -- "radar.search.completed / failed" --> kafka
    kafka -- "resultados" --> api
```

1. **Creación.** La aplicación crea la búsqueda con `POST /api/v1/screenings` y la API valida el sujeto.
   - Calcula las fuentes efectivas: las que están activas y eligió el cliente, acotadas a las de `sources` si el request
     las trae.
   - Marca `Skipped` las búsquedas sin los datos que necesitan y reutiliza la caché vigente.
   - Guarda todo en una sola transacción, con un mensaje de outbox por cada búsqueda pendiente.
2. **Publicación.** El relay del outbox publica cada búsqueda en `radar.search.requested.{perfil}`, según el
   `execution_profile` de la fuente (`http`, `browser` o `python`). Con `Radar:Outbox:SlowSources:Enabled`, AM y GOBPE
   van a `radar.search.requested.slow` (ver [Entrega asíncrona](#entrega-asíncrona-plazos-mensajes-apartados-y-alertas)).
3. **Ejecución.** El worker consulta la fuente con su timeout y su límite de concurrencia y sube las evidencias a Blob
   Storage. Publica el resultado normalizado en `radar.search.completed`, o el error en `radar.search.failed`. No toca la
   base de datos.
4. **Cierre.** La API guarda los resultados, los hallazgos y las evidencias. Cuando ya no queda ninguna búsqueda
   pendiente, cierra el screening:
   - `Completed`, si todas terminaron bien o quedaron `Skipped` (no cuenta como error);
   - `CompletedWithErrors`, si alguna falló o expiró.
5. **Aviso.** Si la aplicación tiene URL de webhook, recibe `screening.completed`. También puede consultar el estado por
   polling.

### Proyectos

| Proyecto | Responsabilidad |
| --- | --- |
| `src/Radar.Contracts` | Mensajes de Kafka y tipos que comparten la API y los workers. |
| `src/Radar.Sources` | Una implementación de `ISourceScraper` por fuente, más el navegador (Playwright), el cotejo de nombres y los clasificadores de riesgo (`IRiskClassifier`). |
| `src/Radar.Execution` | La ejecución en el worker: consumo de Kafka, timeouts, reintentos, evidencias en Blob y publicación del resultado. |
| `src/Radar.Api` | La API REST, la base de datos (EF Core y migraciones DbUp), el outbox, el consumo de resultados, el mantenimiento y los webhooks. |
| `src/Radar.Worker` | El host del worker C#, con los perfiles `Http` y `Browser`. |
| `tests/Radar.UnitTests` | Pruebas unitarias. |
| `tests/Radar.ArchitectureTests` | Reglas de dependencias entre proyectos y convenciones. |

### Base de datos

Hay una sola base, `radar`, con el esquema `radar` y tablas genéricas:

| Grupo | Tablas |
| --- | --- |
| Clientes y canales | `tenants`, `applications`, `application_tenants`, `tenant_sources` |
| Catálogo | `sources`, `risk_categories`, `risk_terms` |
| Búsquedas | `subjects`, `screening_requests`, `screening_subjects`, `source_searches`, `source_results`, `findings`, `evidences` |
| Entrega | `outbox_messages`, `webhook_deliveries` |

- **Sin tablas por fuente.** Todo dato lleva `source_id`. El detalle propio de cada fuente va en
  `source_results.payload`, un JSON con `payload_schema_version`, y los hallazgos normalizados van en `findings`.
- **Aislamiento por cliente.** Los datos de búsqueda llevan `tenant_id`, y EF Core aplica un filtro global por cliente.
- **Migraciones.** Son scripts DbUp en `src/Radar.Api/Resources/Db/Migration`. Al arrancar, la API crea la base si no
  existe, aplica las migraciones y carga el catálogo y los datos de demostración.

## Requisitos

- .NET SDK 10.0.100 o superior (lo fija `global.json`).
- Docker Desktop.
- Microsoft Edge o Google Chrome: SUNAT los usa en modo sin interfaz.
- Windows PowerShell 5.1 o PowerShell 7, para `scripts/dev-up.ps1`.
- Acceso de lectura a los paquetes `FvIntegrityAi.Chassis.*` del feed de `ey-org` en GitHub. `nuget.config` los busca en
  una fuente llamada `github` (o `ey-org`) de tu `NuGet.Config` de usuario. Si no la tienes, agrégala así:

  ```powershell
  gh auth refresh -h github.com -s read:packages
  dotnet nuget add source https://nuget.pkg.github.com/ey-org/index.json --name github `
    -u (gh api user --jq .login) -p (gh auth token) --configfile "$env:APPDATA\NuGet\NuGet.Config"
  ```

## Levantar en local

**Todo con un comando** (infraestructura, compilación, API, worker C#, worker Python y portal):

```powershell
./scripts/radar.ps1            # levanta todo
./scripts/radar.ps1 Status     # qué está corriendo
./scripts/radar.ps1 Stop       # detiene los procesos (-Infra también los contenedores)
```r

Opciones: `-NoWeb`, `-NoPython` y `-Standalone`. Los logs quedan en `.logs/`. Portal en http://localhost:4300 y Swagger en http://localhost:5160/swagger. Lo siguiente explica cada pieza por separado.

Primero, la infraestructura:

```powershell
./scripts/dev-up.ps1
```

El script hace tres cosas:

1. Si no existe `.env`, lo crea desde `.env.example` con una clave aleatoria para SQL Server.
2. Busca el Kafka (`localhost:9094`) y el Azurite (`localhost:10000`) compartidos de forensic-hub:
   - si están los dos, los usa;
   - si no hay ninguno, levanta los propios de Radar (perfil `standalone`);
   - con `-Standalone`, usa los propios aunque estén los compartidos.
3. Levanta SQL Server (contenedor `radar-db`, puerto 1443) y espera a que esté sano.

Después, la API y el worker, cada uno en su terminal:

```powershell
dotnet run --project src/Radar.Api      # http://localhost:5160/swagger
dotnet run --project src/Radar.Worker
```

Al arrancar, la API prepara la base y los dos procesos crean los tópicos de Kafka que falten. Los dos corren en
Development y leen `.env` sin pisar las variables que ya tengas definidas.

| Qué | Dónde |
| --- | --- |
| Swagger UI | http://localhost:5160/swagger |
| OpenAPI | http://localhost:5160/openapi/v1.json |
| Salud de la API | http://localhost:5160/health/live y http://localhost:5160/health/ready |
| Salud del worker | http://localhost:5161/health/live y http://localhost:5161/health/ready |
| Kafka UI (solo con forensic-hub) | http://localhost:8092 |
| SQL Server | `localhost,1443`, usuario `sa`, clave `RADAR_DB_PASSWORD` de `.env` |
| Blob Storage (Azurite) | `localhost:10000`, contenedor `radar-evidences` |

### Detener y volver a levantar

| Para | Haz esto |
| --- | --- |
| Detener la API o el worker | `Ctrl+C` en su terminal. |
| Detener la infraestructura sin perder datos | `docker compose stop`; agrega `--profile standalone` si usaste los contenedores propios. |
| Volver a levantar | `./scripts/dev-up.ps1` y los dos `dotnet run`. |
| Empezar de cero | `docker compose --profile standalone down -v` y vuelve a correr `dev-up.ps1`. Borra la base local y el Azurite propio. |

### Configuración

Lo local ya viene resuelto en `appsettings.Development.json` y `.env`. Estas son las claves que cambian por ambiente;
como variables de entorno, se escriben con `__`:

| Clave | Proceso | Para qué |
| --- | --- | --- |
| `ConnectionStrings__Radar` | API | La base `radar`. |
| `Kafka__BootstrapServers` | API y worker | El broker de Kafka. |
| `Radar__Evidences__ServiceUri` o `Radar__Evidences__ConnectionString` | API y worker | Blob Storage de evidencias. Con `ServiceUri` se autentica con `DefaultAzureCredential`. |
| `Radar__Webhooks__Secrets__{webhookSecretRef}` | API | El secreto HMAC del webhook de cada aplicación. |
| `Jwt__Authority` y `Jwt__Audience` | API | La validación de tokens de Entra ID fuera de Development. |
| `Radar__ApiKeys__Enabled` | API | Acepta claves de API en `X-Api-Key` (`false` por defecto). Ver [Autenticación con clave de API](#autenticación-con-clave-de-api). |
| `Radar__Cors__AllowedOrigins__0` | API | Los orígenes de un front web. |
| `Radar__RateLimiting__Enabled` y `Radar__RateLimiting__CreationsPerMinute` | API | Límite de búsquedas creadas por minuto y cliente (`false` y `60` por defecto). Ver [Rendimiento y capacidad](#rendimiento-y-capacidad). |
| `Radar__Classification__Foundry__Enabled=true`, `Radar__Classification__Foundry__Endpoint` y `Radar__Classification__Foundry__Deployment` | Worker | Activan `foundry-v1`. Sin `Enabled=true` se usa siempre la taxonomía (`taxonomy-v2`), aunque haya endpoint. |
| `Radar__Browser__Channel` o `Radar__Browser__ExecutablePath` | Worker | El navegador de SUNAT: `msedge` por defecto, o `chrome`. |
| `Radar__Reuse__PreviousResult__Mode` y `Radar__Reuse__PreviousResult__MaxBytes` | API | Adjuntar a la solicitud de búsqueda el resultado anterior del sujeto (`previous`, [ADR 0012](docs/adr/0012-reutilizacion-de-resultados.md)): `Off` (por defecto), `Shadow` u `On`, y el tamaño máximo del `payload` adjunto (524288 bytes por defecto). Solo en fuentes con `previousResultMaxDays` > 0 en sus ajustes (AM y GOBPE: 365). |

### Secretos y correo en local

Los secretos (la clave de SendGrid, por ejemplo) **no van en el repositorio**. En local se guardan con
[user-secrets](https://learn.microsoft.com/aspnet/core/security/app-secrets) de .NET: viven en tu perfil de Windows
(`%APPDATA%\Microsoft\UserSecrets`), fuera del repo. La API y el worker corren en `Development` (lo fija su
`launchSettings.json`, que usa `scripts\radar.ps1`) y en ese ambiente leen user-secrets, que pisan a `appsettings*.json`.
Cada proyecto tiene su propio almacén: el correo lo envía la API, por eso las claves de `Radar:Email` se guardan en
`src\Radar.Api`.

```powershell
dotnet user-secrets set "Radar:Email:Enabled" "true" --project src\Radar.Api
dotnet user-secrets set "Radar:Email:Provider" "SendGrid" --project src\Radar.Api
dotnet user-secrets set "Radar:Email:FromAddress" "<remitente-verificado-en-sendgrid>" --project src\Radar.Api
dotnet user-secrets set "Radar:Email:SendGridApiKey" "<clave-de-sendgrid>" --project src\Radar.Api
dotnet user-secrets list --project src\Radar.Api
```

- `Provider` es `SendGrid` (envía de verdad) o `File` (valor por defecto: guarda cada correo como `.eml` en
  `DropDirectory` y **no sale**; no necesita clave, basta `Enabled` y `FromAddress`).
- `SendGridApiKey` necesita permiso *Mail Send*, y `FromAddress` debe ser un remitente o dominio verificado en SendGrid.
- `Radar:Email:PortalBaseUrl` (por defecto `http://localhost:4300`, válido para `File`): con `SendGrid` es obligatorio y
  debe ser la URL `https` pública del portal, con su prefijo de ruta si lo tiene (p. ej. `https://<host>/radar`).
  Opcional: `Radar:Email:FromName`.
- Foundry no usa clave (solo Entra ID con `az login`); el endpoint y el despliegue se guardan en el worker, que elige el
  clasificador: `dotnet user-secrets set "Radar:Classification:Foundry:Endpoint" "<endpoint>" --project src\Radar.Worker`
  y lo mismo con `Radar:Classification:Foundry:Deployment`.
- Quitar uno: `dotnet user-secrets remove "Radar:Email:SendGridApiKey" --project src\Radar.Api`; todos:
  `dotnet user-secrets clear --project src\Radar.Api`.
- Reinicia con `.\scripts\radar.ps1 Stop` y `.\scripts\radar.ps1 Up`: la configuración se lee al arrancar. La pantalla
  de Monitoreo muestra qué falta si el correo no sale.

## Probar en Swagger

Abre http://localhost:5160/swagger. En local no hay login: la autenticación de desarrollo toma la aplicación y los roles
de unos headers, que Swagger muestra en cada endpoint.

| Header | Para qué | En local |
| --- | --- | --- |
| `X-Radar-Tenant` | El cliente por el que actúas. | `demo-a` o `demo-b`. Es obligatorio, porque `radar-dev-local` atiende a los dos. |
| `X-Radar-Application` | La aplicación que llama. Solo existe en Development. | Si lo dejas vacío, se usa `radar-dev-local`. |
| `X-Radar-Roles` | Los roles, separados por comas. Solo existe en Development. | Si lo dejas vacío, se conceden todos. |
| `Idempotency-Key` | Opcional en `POST /screenings`. | Hasta 100 caracteres (letras, dígitos y `_ . : -`). Si la repites con el mismo cuerpo, recibes la búsqueda ya creada. Se aplica por aplicación y cliente, y se conserva 24 horas (`Radar:Maintenance:IdempotencyKeyRetentionHours`); pasado ese plazo la misma clave vuelve a crear una búsqueda nueva. |
| `If-Match` | Opcional en los `PATCH` y `PUT` de `/admin`. | El `ETag` que recibiste al leer el registro (también viene en su campo `version`). Si cambió, la API responde 412 `PRECONDITION_FAILED` y no modifica nada. Sin la cabecera, el cambio se aplica como antes. |

En Development, el arranque de la API carga estos datos de demostración (no existen en QA, stg ni prod: una migración los retira de los entornos ya desplegados):

| Cliente | Fuentes elegidas |
| --- | --- |
| `demo-a`, Demo client A | `AM`, `OFAC`, `ONU` y `SUNAT` |
| `demo-b`, Demo client B | `AM`, `OFAC` y `ONU` |

También carga la aplicación `radar-dev-local`, vinculada a los dos clientes. `ihub-ai` e `integrity-plus` sí viven en
el catálogo de todos los entornos, registradas pero todavía sin clientes.

La migración `V20261204000100__remove_development_seeds.sql` borra de los entornos desplegados solo esas filas exactas
(`demo-a`, `demo-b` y `radar-dev-local`, por id y código). Si alguna ya tiene búsquedas o entregas de webhook, no se
borra: se desactiva y se le quitan los vínculos.

### Recorrido

1. Llama `GET /api/v1/tenant` con `X-Radar-Tenant: demo-a`: verás el cliente, la aplicación y sus fuentes. Sin el header
   responde 400 `TENANT_REQUIRED`.
2. `GET /api/v1/sources` devuelve el catálogo activo, con `selected` y lo que necesita cada fuente (`requirements`).
3. `GET /api/v1/risk-categories` devuelve las 14 categorías del Mapeo de Riesgos con sus términos.
4. Llama `POST /api/v1/screenings` con `demo-a` y el ejemplo de Alicorp de abajo. Responde 201 con la búsqueda y sus
   búsquedas por fuente.
5. Repite `GET /api/v1/screenings/{id}` cada pocos segundos, hasta que `status` sea `Completed` o
   `CompletedWithErrors`.
6. `GET /api/v1/screenings/{id}/results` devuelve el nivel de riesgo y, por fuente, el resumen, los hallazgos, el
   `payload` y las evidencias.
7. Descarga una evidencia con `GET /api/v1/evidences/{id}/content`, usando un `id` de `evidences[]`.
8. Repite el paso 4 con `demo-b`: esta vez salen 3 búsquedas, porque `demo-b` no eligió SUNAT.

### Ejemplos

Una empresa peruana: con `demo-a` se busca en OFAC, ONU, SUNAT y AM, y con `demo-b`, en todas menos SUNAT.

```json
{
  "externalReference": "caso-123",
  "subject": {
    "name": "ALICORP S.A.A.",
    "type": "Company",
    "country": "PE",
    "taxId": "20100055237"
  }
}
```

Una persona sancionada: SUNAT no aplica a personas, así que no se crea su búsqueda. El nivel de riesgo sale `High` por
OFAC.

```json
{
  "subject": {
    "name": "NICOLAS MADURO MOROS",
    "type": "Person",
    "country": "VE"
  }
}
```

Una empresa sin RUC: SUNAT queda `Skipped`, con `errorCode: MissingTaxId`, y las demás fuentes siguen.

```json
{
  "subject": {
    "name": "EMPRESA DE PRUEBA S.A.C.",
    "type": "Company",
    "country": "PE"
  }
}
```

Para buscar solo en algunas fuentes, agrega `"sources": ["OFAC", "ONU"]`. Solo puedes pedir fuentes que el cliente
eligió; si pides otra, recibes 422 `SOURCE_NOT_ENABLED`. Sin `sources`, o con la lista vacía, se usan todas las del
cliente.

El sujeto tiene cuatro campos: `name`, `type` (`Company` o `Person`), `country` (ISO alfa-2) y `taxId` (letras y
dígitos, hasta 30). `externalReference` es opcional y opaca: Radar la guarda y la devuelve sin interpretarla.

`documentType` es un campo opcional del sujeto (mayúsculas, dígitos y `_`, hasta 20; por ejemplo `RUC`, `DNI`, `NIT`). `taxId` sigue siendo solo el número y las fuentes siguen buscando con él; el tipo se guarda y se devuelve en la búsqueda (`subject.documentType`). Además, cada búsqueda registra quién la pidió (`requestedBy`) y su origen (`origin`: `Manual` o `Automatic`, esta última para el monitoreo programado).

`GET /screenings` acepta, además de `status` y `externalReference`, los filtros `subjectName` (contiene), `subjectType`, `requestedBy`, `origin`, `requestedFrom` y `requestedTo` (fechas ISO), y cada elemento trae `requestedBy`, `origin`, `subjectDocumentType` y `subjectTaxId`. `GET /sources` suma `lastRetrievedAt`: la última vez que se consultó en vivo cada fuente. Migración aditiva `V20261207000000__screening_actor_and_document_type.sql`.

**Fuentes que no aplican.** `GET /screenings/{id}` trae, además, `selectedCount` (fuentes elegidas por el cliente al crear la búsqueda) y `notApplicable` (`[{ "source": "SUNAT", "reason": "SubjectTypeNotSupported" }]`): las elegidas que no se consultaron porque el sujeto es de otro tipo (`SubjectTypeNotSupported`) o de otro país (`CountryMismatch`). Esas fuentes no crean búsqueda, así que `searches` no las incluye; una fuente nacional sin país en el sujeto no aparece aquí, sino en `searches` como `Skipped`/`MissingCountry`. Se calculan y guardan al crear la búsqueda (migración aditiva `V20261231100000__screening_not_applicable.sql`); en las anteriores los campos no vienen. El webhook suma `summary.notApplicable` (cantidad, opcional). Ambos campos son opcionales y no cambian la versión del contrato.

### Qué mirar

**En `GET /screenings/{id}`, dentro de `searches[]`**, cada búsqueda por fuente trae:

- `status`: `Pending`, `Running`, `Completed`, `Failed`, `Expired` o `Skipped`;
- `fromCache`, `attempts` y `durationMs`;
- si falló o se saltó, `errorCode` y `errorMessage`.

**En `GET /screenings/{id}/results`**, por cada sujeto:

- `riskLevel`: la severidad más alta de sus hallazgos (`None`, `Low`, `Medium` o `High`);
- `sources[].result.findings[]`: `riskCategory`, `severity`, `criterion`, `involvement`, `classifierVersion`,
  `relevance`, `matchedName`, `score`, `description`, `eventDate` y `url`;
- `sources[].result.payload`: el detalle propio de la fuente. En AM, `payload.articles[]` trae cada nota revisada con su
  clasificación (`summary`, `evidenceQuote` e `involvement`) o con el motivo por el que se descartó;
- `sources[].result.evidences[]`: el `href` para descargar cada evidencia.

## Endpoints

Todos van bajo `/api/v1`. Los de cliente necesitan `X-Radar-Tenant` cuando la aplicación actúa por varios clientes; los
de `admin/*` no lo llevan.

| Método y ruta | Qué hace | Rol |
| --- | --- | --- |
| `GET /sources` | Devuelve el catálogo activo, con la selección del cliente | Cualquier rol |
| `GET /risk-categories` | Devuelve las categorías de riesgo y sus términos | Cualquier rol |
| `GET /tenant` | Devuelve el cliente actual, la aplicación y las fuentes elegidas | Cualquier rol |
| `PUT /tenant/sources` | Reemplaza la selección de fuentes del cliente en la aplicación que llama | `Sources.Select` |
| `POST /screenings` | Crea una búsqueda | `Screenings.Create` |
| `GET /screenings` | Lista las búsquedas, paginadas | `Screenings.Read` |
| `GET /screenings/{id}` | Devuelve el estado de la búsqueda y de cada fuente | `Screenings.Read` |
| `GET /screenings/{id}/results` | Devuelve los resultados, los hallazgos y las evidencias | `Screenings.Read` |
| `GET /screenings/{id}/report.pdf` | Descarga el reporte PDF de una búsqueda terminada (409 `SCREENING_NOT_COMPLETED` si sigue en curso) | `Screenings.Read` |
| `POST /screenings/{id}/cancel` | Cancela una búsqueda que sigue en curso | `Screenings.Create` |
| `GET /suppliers` y `GET /suppliers/{id}` | Lista (paginada; filtros `q`, `status`, `hasFindings`, `country`, `documentType`, `thirdPartyType`, `sector`, `riskLevel`) y lee los terceros del cliente | `Screenings.Read` |
| `GET /suppliers/export.xlsx` | Descarga el inventario de terceros en Excel (mismos filtros que la lista, columnas en español, tope `MaxExportRows`) | `Screenings.Read` |
| `GET /suppliers/{id}/screenings` | Lista paginada de las búsquedas (manuales y automáticas) de un tercero, la más reciente primero | `Screenings.Read` |
| `POST /suppliers`, `PUT /suppliers/{id}`, `POST /suppliers/{id}/archive` y `POST /suppliers/{id}/restore` | Agregan, reemplazan, archivan y restauran un proveedor | `Screenings.Create` |
| `GET /suppliers/{id}/results` | Devuelve los resultados de la última búsqueda del proveedor | `Screenings.Read` |
| `POST /suppliers/import` | Carga proveedores desde un Excel (`multipart/form-data`, campo `file`) | `Screenings.Create` |
| `GET /suppliers/imports` y `GET /suppliers/imports/{id}` | Lista las cargas y devuelve una con sus filas rechazadas | `Screenings.Read` |
| `GET /suppliers/template` | Descarga la plantilla Excel | `Screenings.Read` |
| `POST /suppliers/screenings` | Escanea los proveedores elegidos (`supplierIds`) o todos los activos (`all`) | `Screenings.Create` |
| `GET /monitoring/settings` y `PUT /monitoring/settings` | Leen y reemplazan la configuración de monitoreo del cliente | `Screenings.Read` / `Screenings.Create` |
| `GET /dashboard` | Inicio del cliente: proveedores por riesgo, última corrida, notificaciones sin leer y proveedores con hallazgos | `Screenings.Read` |
| `GET /monitoring/schedules` y `POST /monitoring/schedules` | Listan (paginado, `q` busca por nombre) y crean programaciones de monitoreo: varias por cliente, cada una con su alcance, frecuencia, zona horaria y destinatarios (hasta 20) | `Screenings.Read` / `Screenings.Create` |
| `GET /monitoring/schedules/preview` | Cuenta los proveedores que incluiría un alcance (`all`, `thirdPartyTypes`, `sectors`, `countries`, `riskLevels`, `personTypes`) sin guardar nada | `Screenings.Read` |
| `GET /monitoring/schedules/{id}`, `PUT /monitoring/schedules/{id}` y `DELETE /monitoring/schedules/{id}` | Leen, reemplazan y eliminan una programación (las corridas pasadas se conservan con su programación y su frecuencia y alcance de entonces; el nombre se puede reutilizar) | `Screenings.Read` / `Screenings.Create` |
| `POST /monitoring/schedules/{id}/run` | Revisa ahora los proveedores del alcance de esa programación (202); no mueve su próxima revisión | `Screenings.Create` |
| `POST /monitoring/email-test` | Envía ahora un correo de prueba al primer destinatario de la configuración (o a quien lo pide) y lo registra en la trazabilidad. Responde 200 también si falla: `succeeded`, `issue` (`NotEnabled`, `UnknownProvider`, `MissingFromAddress`, `MissingApiKey`, `MissingPortalBaseUrl`, `NoRecipients`, `ProviderFailed`) y `error`, sin secretos | `Screenings.Create` |
| `POST /monitoring/runs` | Lanza ahora una revisión de todos los proveedores activos (202) | `Screenings.Create` |
| `GET /monitoring/runs`, `GET /monitoring/runs/{id}` y `GET /monitoring/runs/{id}/changes` | Historial paginado, una corrida y los cambios por proveedor (filtro `kind`) | `Screenings.Read` |
| `GET /notifications`, `GET /notifications/unread-count` | Notificaciones de la bandeja del cliente (paginadas; filtro `unread`; las archivadas se excluyen y `archived=true` lista solo las archivadas) y cuántas de la bandeja faltan por leer | `Screenings.Read` |
| `GET /notifications/deliveries` | Trazabilidad de los correos de monitoreo (paginada; filtros `from`/`to` sobre la fecha de creación): fecha de envío (UTC), destinatario, canal, estado, asunto, corrida y nombre del adjunto | `Screenings.Read` |
| `POST /notifications/{id}/read` y `POST /notifications/read-all` | Marcan una o todas las de la bandeja como leídas | `Screenings.Read` |
| `POST /notifications/{id}/archive` y `POST /notifications/{id}/unarchive` | Archivan una notificación (también la marcan como leída) o la devuelven a la bandeja sin cambiar si está leída; el archivo es compartido por todo el cliente (ADR 0006) | `Screenings.Read` |
| `GET /evidences/{id}/content` | Descarga una evidencia | `Screenings.Read` |
| `GET /me` | Devuelve la identidad del usuario que llama | Cualquier rol |
| `GET /me/projects` | Devuelve los proyectos del usuario que llama, con el `color` de cada aplicación y el `logoVersion` de cada cliente (`null` si no tiene) | Cualquier rol |
| `GET /me/tenants/{code}/logo` | Devuelve el logo de un cliente (PNG, JPEG o WebP) con `ETag` = `logoVersion`, `Cache-Control: private, no-cache` y `X-Content-Type-Options: nosniff`; con `If-None-Match` responde 304. No usa `X-Radar-Tenant`. Una persona de EY o una aplicación con `Tenants.Manage` ve cualquier cliente; un usuario `Client`, solo los suyos; otra aplicación, solo los clientes vinculados a ella (si no, 403 `TENANT_NOT_ALLOWED`) | Cualquier rol |
| `GET /admin/executions` | Lista las ejecuciones por fuente, para operar el servicio | `Tenants.Manage` |
| `GET /admin/executions/{id}/calls` | Registro de llamadas de una ejecución: cada intento de cada fuente contra su servicio externo (host, estado HTTP, duración, espera, detalle censurado y, en las fallidas, de quién fue la falla: `faultKind` = `SourceDown`, `Network`, `Tls`, `Blocked`, `Changed`, `Ours` o `Unknown`, la fase `phase` (`Dns`, `Connect`, `Tls`, `Request`, `Response`, `Parse`) y `exceptionType`, que solo trae tipo y nombre de error, nunca el mensaje; se deduce del tipo de excepción, el estado HTTP o el código de error, y es nulo en filas anteriores o de workers que no clasifican). Vacío si `Radar:Diagnostics:CaptureCalls` está apagado; se purga a los `Radar:Maintenance:SourceCallRetentionDays` días (30 por defecto) | `Tenants.Manage` |
| `GET /admin/notifications` y `GET /admin/notifications/unread-counts` | Bandeja de todos los clientes activos para los administradores de EY: notificaciones paginadas, las más recientes primero, con `tenantId`, `tenantCode` y `tenantName` (filtros `tenantId` y `unread`), y cuántas faltan por leer en cada cliente (solo los que tienen alguna). No usa `X-Radar-Tenant`; para marcar una como leída se usa `POST /notifications/{id}/read` con el `X-Radar-Tenant` de su cliente, así que lo leído sigue siendo del equipo de ese cliente (ADR 0006) | `Tenants.Manage` |
| `GET /admin/webhook-deliveries` y `POST /admin/webhook-deliveries/{id}/replay` | Lista las entregas de webhook (por defecto las `Failed`) y reintenta una | `Tenants.Manage` |
| `GET /admin/outbox` y `POST /admin/outbox/{id}/replay` | Lista los mensajes que el relay apartó y los devuelve a la cola | `Tenants.Manage` |
| `GET /admin/application-catalog` | Catálogo inicial de aplicaciones (código, nombre, descripción). Ya no lo usa el portal: el maestro es `/admin/applications` | `Tenants.Manage` |
| `GET` y `POST /admin/users`, `GET` y `PATCH /admin/users/{id}` | Administran los usuarios | `Tenants.Manage` |
| `GET` y `PATCH /admin/sources[/{code}]` | Leen y ajustan el catálogo completo, con su configuración | `Sources.Manage` |
| `PUT` y `DELETE /admin/sources/{code}/endpoints/{key}`, `GET /admin/sources/{code}/changes` | Cambian una dirección de la fuente, restauran su valor por defecto (el primer valor anterior del historial) y consultan el historial de cambios | `Sources.Manage` |
| `GET /sources/{code}/endpoints[/changes]` | Direcciones de la fuente e historial (sin credenciales); `websiteUrl` se ve en el catálogo | `Sources.Select` (sin claves de API) |
| `GET`, `POST` y `PATCH /admin/tenants[/{code}]` | Administran los clientes; la lectura incluye `logoVersion` | `Tenants.Manage` |
| `PUT` y `DELETE /admin/tenants/{code}/logo` | Sube (multipart, campo `file`) o quita el logo del cliente: uno por cliente, sea cual sea la aplicación. PNG, JPEG o WebP de hasta 256 KB, reconocido por su contenido (nunca SVG). `PUT` devuelve el cliente con su nuevo `logoVersion`; `DELETE` responde 204 aunque no tuviera logo | `Tenants.Manage` |
| `GET`, `POST` y `PATCH /admin/applications[/{code}]` | Administran el maestro de aplicaciones (código, nombre, descripción opcional, estado y `color`); el portal lo muestra en el menú Aplicaciones | `Tenants.Manage` |
| `PUT /admin/applications/{code}/tenants` | Reemplaza los clientes de una aplicación | `Tenants.Manage` |
| `GET` y `POST /admin/applications/{code}/api-keys` | Lista (nunca el secreto ni el hash) y emite claves de API de la aplicación, de hasta 2 activas (ADR 0013). El cuerpo es `{"roles":["Screenings.Create","Screenings.Read"],"expiresInDays":180}`: los roles permitidos son `Screenings.Create`, `Screenings.Read` y `Sources.Select`; `expiresInDays` va de 1 a 365 (180 por defecto). La clave (`rdr_{keyId}_{secreto}`) se devuelve solo en el `POST`, con `Cache-Control: no-store`; Radar guarda únicamente su SHA-256. Con `Radar__ApiKeys__Enabled=true` la clave autentica peticiones de cliente (ver [Autenticación con clave de API](#autenticación-con-clave-de-api)) | `Tenants.Manage` |
| `DELETE /admin/applications/{code}/api-keys/{id}` | Revoca una clave; responde 204 también si ya estaba revocada. Con `Radar__ApiKeys__Enabled=true` la clave autentica peticiones de cliente (ver [Autenticación con clave de API](#autenticación-con-clave-de-api)) | `Tenants.Manage` |
| `PUT /admin/applications/{code}/tenants/{tenant}/sources` | Reemplaza las fuentes de un cliente en esa aplicación, sin actuar como él | `Tenants.Manage` |
| `GET` y `POST /admin/subject-type-aliases`, `PUT` y `DELETE /admin/subject-type-aliases/{id}` | Administran los alias que los integradores pueden enviar como tipo de sujeto (ver [Alias del tipo de sujeto](#alias-del-tipo-de-sujeto)) | `Tenants.Manage` |

- **Paginación de `GET /screenings`:**
  - `page` empieza en 0;
  - `size` vale 20 por defecto, con un máximo de 100;
  - `sortBy` acepta `requestedAt`, `completedAt` o `status`, y por defecto ordena por `requestedAt` descendente;
  - para cambiar el orden, usa `sortDirection`;
  - filtra con `status` y `externalReference`.
- **Roles.** Son los app roles de Entra ID: `Screenings.Create`, `Screenings.Read`, `Sources.Select`, `Sources.Manage` y
  `Tenants.Manage`.
- **Autenticación fuera de Development.** La API valida el token de Entra ID. Reconoce a la aplicación por el claim `azp`
  o `appid`, que debe coincidir con el `entraAppId` registrado.

### Contrato OpenAPI

El contrato vigente está en `contracts/openapi/radar-v1.json`, generado desde la API en ejecución. Si cambias una ruta, un modelo o un `code`, regéneralo y commitéalo:

```powershell
$env:RADAR_UPDATE_CONTRACTS = '1'; dotnet test tests/Radar.IntegrationTests --filter OpenApiContractTests
```

Sin esa variable, la prueba falla si el contrato servido difiere del commiteado. Esa misma prueba verifica que esta guía documente cada ruta.

### Esquemas de los mensajes Kafka

Los mensajes entre la API y los workers (`radar.search.requested`, `radar.search.completed` y `radar.search.failed`) tienen su JSON Schema en `contracts/messages/*.schema.json`, generado desde los records de `Radar.Contracts`. El worker Python los usa en sus pruebas para validar lo que publica. Si cambias un mensaje, regenéralos y commitéalos:

```powershell
$env:RADAR_UPDATE_CONTRACTS = '1'; dotnet test tests/Radar.UnitTests --filter MessageSchemaContractTests
```

Reglas de compatibilidad al consumir:

- Cada consumidor lee su versión (N) y la anterior (N-1), para poder desplegar productor y consumidor en cualquier orden.
- El header `event-type` es obligatorio y debe coincidir con el mensaje y con `schemaVersion`.
- Un mensaje ilegible, sin `event-type`, de otro tipo o de una versión no soportada va a la DLQ (`<tópico>.dlt`) y suma a la métrica `radar.messages.rejected` (meter `ForensicHub.Radar.Messaging`, que el chasis ya recolecta, con las etiquetas `topic` y `reason`).

### Errores
Los errores siguen el formato `application/problem+json` (RFC 9457) e incluyen `code` y `traceId`. `type` es la URL de la
categoría HTTP (RFC 9110) e `instance` es la ruta de la solicitud. Programa contra `code`, no contra `detail`. El catálogo
también está en el contrato OpenAPI, y una prueba verifica que esta tabla lista todos los códigos.

| HTTP | `code` | Cuándo |
| --- | --- | --- |
| 400 | `INVALID_FIELD`, `BAD_REQUEST` | Hay datos inválidos. Por ejemplo, un `type` que no es `Company` ni `Person`, o un `taxId` con caracteres que no son letras ni dígitos. |
| 400 | `TENANT_REQUIRED` | La aplicación actúa por varios clientes y falta `X-Radar-Tenant`. |
| 403 | `APPLICATION_NOT_REGISTERED` | La aplicación no está registrada o está inactiva. |
| 403 | `API_KEY_NOT_ALLOWED` | Una clave de API llamó a un endpoint que no está abierto a claves. |
| 403 | `TENANT_NOT_ALLOWED` | El cliente no existe, está inactivo o la aplicación no está vinculada a él. |
| 400 | `API_KEY_ROLE_NOT_ALLOWED` | Una clave de API necesita al menos un rol y solo puede tener `Screenings.Create`, `Screenings.Read` o `Sources.Select`. |
| 400 | `APPLICATION_COLOR_INVALID` | El `color` de la aplicación no es una clave de la paleta: `navy`, `burgundy`, `forest`, `plum`, `teal` o `umber` (`null` lo quita). |
| 400 | `TENANT_LOGO_INVALID` | No enviaste el logo en el campo `file` del multipart, o está vacío. |
| 404 | `TENANT_LOGO_NOT_FOUND` | El cliente no tiene logo. |
| 400 | `SUBJECT_TYPE_ALIAS_INVALID` | El alias del tipo de sujeto está vacío, pasa de 100 caracteres, no tiene letras ni dígitos, es `Company` o `Person`, o falta su `type`. |
| 404 | `SUBJECT_TYPE_ALIAS_NOT_FOUND` | No existe ese alias del tipo de sujeto. |
| 409 | `SUBJECT_TYPE_ALIAS_EXISTS` | Otro alias ya cubre ese valor (se compara normalizado). |
| 404 | `SUPPLIER_NOT_FOUND`, `SUPPLIER_IMPORT_NOT_FOUND`, `SCREENING_NOT_FOUND`, `EVIDENCE_NOT_FOUND`, `SOURCE_NOT_FOUND`, `TENANT_NOT_FOUND`, `APPLICATION_NOT_FOUND`, `API_KEY_NOT_FOUND`, `USER_NOT_FOUND`, `DELIVERY_NOT_FOUND`, `OUTBOX_MESSAGE_NOT_FOUND`, `MONITORING_RUN_NOT_FOUND`, `NOTIFICATION_NOT_FOUND`, `SCHEDULE_NOT_FOUND`, `SOURCE_ENDPOINT_NOT_FOUND` | No existe, o no existe para ese cliente. |
| 400 | `SUPPLIER_IMPORT_INVALID` | El archivo de proveedores no es un `.xlsx` válido, su encabezado no es exactamente `name`, `type`, `country`, `taxId`, o no trae filas. |
| 409 | `SUPPLIER_CONFLICT` | El cliente ya tiene ese proveedor (mismo país y `taxId`; sin `taxId`, mismo país, tipo y nombre). |
| 409 | `API_KEY_LIMIT_REACHED` | La aplicación ya tiene 2 claves de API activas; revoca una antes de emitir otra. |
| 409 | `SCHEDULE_NAME_TAKEN` | Ya hay otra programación del cliente con ese nombre (sin distinguir mayúsculas). |
| 409 | `SCHEDULE_LIMIT_REACHED` | El cliente ya tiene el máximo de programaciones (`Radar:Monitoring:MaxSchedulesPerTenant`, 20). |
| 409 | `MONITORING_RUN_IN_PROGRESS` | Ya hay una corrida de monitoreo abierta para el cliente. |
| 429 | `MONITORING_RUN_TOO_SOON` | Lanzaste otra corrida manual antes de `Radar:Monitoring:ManualRunCooldownMinutes`. |
| 429 | `RATE_LIMITED` | El cliente llegó a su límite de búsquedas por minuto (`Radar:RateLimiting`); reintenta después de los segundos de `Retry-After`. |
| 409 | `SCREENING_NOT_COMPLETED` | Pediste el reporte PDF de una búsqueda que aún no termina. |
| 409 | `SOURCE_ENDPOINT_NO_DEFAULT` | La dirección no tiene valor por defecto registrado; no se puede restaurar. |
| 409 | `SOURCE_IN_USE` | Intentaste eliminar una fuente que ya tiene búsquedas o resultados; deshabilítala. |
| 409 | `IDEMPOTENCY_CONFLICT` | Repetiste una `Idempotency-Key` con otro cuerpo. |
| 409 | `CODE_CONFLICT` | Ya hay un cliente o una aplicación con ese código, o otra persona cambió el mismo registro a la vez. |
| 412 | `PRECONDITION_FAILED` | Enviaste `If-Match` y el registro cambió desde que lo leíste: léelo otra vez y reintenta con su nuevo `ETag`. |
| 413 | `SUPPLIER_IMPORT_TOO_LARGE` | El archivo pesa más que `Radar:Suppliers:MaxImportFileBytes` o tiene más filas que `MaxImportRows`. |
| 413 | `TENANT_LOGO_TOO_LARGE` | El logo pesa más de 256 KB. |
| 415 | `TENANT_LOGO_UNSUPPORTED` | El logo no es PNG, JPEG ni WebP, o su contenido no coincide con el tipo declarado. |
| 422 | `SUPPLIER_SCREENING_LIMIT_EXCEEDED` | Pediste escanear más proveedores que `Radar:Suppliers:MaxScreeningsPerRequest`. |
| 422 | `NO_SOURCES_SELECTED` | El cliente no eligió ninguna fuente activa. |
| 422 | `SOURCE_NOT_ENABLED` | Pediste una fuente que el cliente no eligió. |
| 422 | `SOURCE_NOT_AVAILABLE` | Al elegir fuentes, incluiste una que no existe o no está activa. |

Cada búsqueda por fuente puede terminar con uno de estos `errorCode`:

| `errorCode` | Qué pasó |
| --- | --- |
| `MissingTaxId`, `InvalidTaxId`, `MissingCountry` | Falta un dato que la fuente necesita, o no es válido. La búsqueda queda `Skipped`. |
| `Timeout` | La fuente no respondió dentro de su `timeoutSeconds`. |
| `SourceUnavailable` | La fuente está caída o respondió con error. |
| `AntiBotChallenge`, `CaptchaRequired`, `RateLimited` | La fuente bloqueó la consulta. |
| `ConsultantIdentityRequired` | La fuente exige identificar a quien consulta. |
| `ParseError` | Cambió el formato de la fuente. |
| `UnsupportedSource`, `WorkerError` | El worker no tiene implementación para la fuente, o falló. |
| `Expired` | Ningún worker respondió a tiempo (15 minutos por defecto; ver «Entrega asíncrona: plazos»). |

## Proveedores (cartera por cliente)

Cada cliente mantiene **su** cartera de proveedores, aislada de las de los demás clientes (mismo filtro global por cliente que las búsquedas). Un proveedor tiene exactamente los cuatro parámetros de una búsqueda: `name`, `type` (`Company` o `Person`), `country` y `taxId` (RUC, NIF, RUT u otro id tributario; opcional), más datos de inventario opcionales (ver «Inventario de terceros»).

- **País.** Se guarda como ISO 3166-1 alfa-2. Se acepta el código alfa-2 o alfa-3 (`PE`, `PER`) o el nombre en español o inglés (`Perú`, `Spain`).
- **Identidad (decisión).** Un proveedor es único por cliente según el país y el `taxId`; así, renombrarlo no crea un duplicado. Sin `taxId`, es único por país, tipo y nombre normalizado (sin tildes, mayúsculas ni forma legal). La clave es un SHA-256 en `suppliers.supplier_key`, con índice único por cliente.
- **Carga por Excel (`POST /suppliers/import`).**
  - Plantilla: `GET /suppliers/template` (encabezado en español, un ejemplo, listas desplegables de tipo de persona, país, tipo de documento, tipo de tercero y sector, y hojas `paises` y `sectores`).
  - Lee la hoja `suppliers` o, si no existe, la primera. El encabezado lleva `name`, `type`, `country` y `taxId` (o `razón social`, `tipo de persona`, `país` y `número de documento`) y, opcionalmente, `nombre comercial`, `tipo de documento`, `tipo de tercero` y `sector`, en cualquier orden; un archivo de las cuatro columnas antiguas se sigue aceptando. Las columnas desconocidas se rechazan. Los tipos aceptan `Persona jurídica` y `Persona natural` (y los valores antiguos `Empresa`, `Persona`, `Company`, `Person`). Una celda vacía de inventario deja el dato como estaba.
  - Un archivo inválido (extensión o tipo de contenido que no es `.xlsx`, no es un libro Excel, encabezado incorrecto, vacío) se rechaza entero con `SUPPLIER_IMPORT_INVALID`. Demasiado grande o con demasiadas filas: `SUPPLIER_IMPORT_TOO_LARGE`.
  - Si el archivo es válido, cada fila se valida sola: las buenas se aplican y las malas se informan con su número de fila, el campo y un código (`NAME_INVALID`, `TYPE_INVALID`, `COUNTRY_INVALID`, `TAX_ID_INVALID`, `TRADE_NAME_INVALID`, `DOCUMENT_TYPE_INVALID`, `THIRD_PARTY_TYPE_INVALID`, `SECTOR_INVALID`, `DUPLICATE_IN_FILE`; en un duplicado dentro del archivo gana la primera fila).
  - Es idempotente (upsert por identidad): subir el mismo archivo dos veces no cambia nada. La respuesta cuenta `created`, `updated` (incluye reactivar un proveedor archivado), `skipped` (sin cambios) y `errorCount`. Cada carga queda registrada con quién la hizo, cuándo y sus errores.
- **Escaneo en lote (`POST /suppliers/screenings`).** Crea una búsqueda por proveedor activo a través del mismo camino que `POST /screenings` (mismas fuentes, límites, outbox e idempotencia), con `externalReference` = `supplier:{id}`. `Idempotency-Key` (hasta 60 caracteres) se combina con el id de cada proveedor. Un proveedor que falla no detiene al resto: aparece en `failed`. Los archivados se omiten (`skipped`).
- **Último resultado.** Cada proveedor guarda el id, el estado y la severidad más alta (`riskLevel`) de su última búsqueda, y la fecha en que se pidió; se actualizan al completarse la búsqueda. Si cambian sus datos, se borra.
- **Inventario de terceros (lote B).** Además de los cuatro parámetros, un tercero guarda datos de inventario opcionales que **no** intervienen en la búsqueda: `tradeName` (nombre comercial), `documentType` (RUC, DNI, CE, PASAPORTE, NIT, ...), `thirdPartyType` (`Supplier`, `Customer`, `Partner`, `Other`: Proveedor, Cliente, Socio, Otro) y `sector` (catálogo: `Agriculture`, `Mining`, `Energy`, `Construction`, `Manufacturing`, `Commerce`, `Financial`, `Technology`, `Telecommunications`, `Health`, `Education`, `Transport`, `RealEstate`, `Services`, `Government`, `Other`). La razón social es `name` y el estado de la relación es `status` (Activo/Inactivo). La vista suma `matchCount` (coincidencias de la última búsqueda terminada, `suppliers.last_match_count`) y `reviewFrequency` (texto de la frecuencia de monitoreo del cliente). Más detalle en el ADR 0008.
- **Roles.** Se reutilizan los de las búsquedas: `Screenings.Read` para leer y `Screenings.Create` para modificar, cargar y escanear.
- **Configuración (`Radar:Suppliers`).**

| Clave | Por defecto | Qué limita |
| --- | --- | --- |
| `MaxImportRows` | 2000 | Filas de datos por archivo |
| `MaxImportFileBytes` | 2097152 | Tamaño del archivo |
| `MaxScreeningsPerRequest` | 200 | Proveedores por solicitud de escaneo |
| `MaxExportRows` | 50000 | Filas del Excel del inventario |

- **Librería Excel.** `DocumentFormat.OpenXml` (Microsoft, licencia MIT). Se descartó EPPlus (licencia comercial) y ClosedXML (arrastra dependencias con otras licencias). Se protege de «zip bombs» con un tope de 50 MB descomprimido.

## Monitoreo periódico y notificaciones

Cada cliente elige cada cuánto se vuelven a escanear sus proveedores activos y cómo se entera de los cambios (decisiones en el [ADR 0006](docs/adr/0006-monitoreo-y-notificaciones.md)).

- **Configuración (`PUT /monitoring/settings`).** `enabled`, `frequency` (`Daily`, `Weekly`, `Biweekly`, `Monthly`), `timeOfDay` (`HH:mm`), `timeZone` (id IANA; `UTC` por defecto), `dayOfWeek` (0 = domingo), `dayOfMonth` (los meses cortos usan su último día) y `notifyOnlyOnChanges` (`true`: no hay resumen si nada cambió; `false`: siempre hay resumen). La respuesta trae `nextRunAt` y `lastRunAt`.
- **Programaciones múltiples (ADR 0009).** Un cliente puede tener varias programaciones (`monitoring_schedules`), por ejemplo «Críticos: cada semana» y «Resto: cada mes». Cada una tiene `name` (1–80, único por cliente), `enabled`, frecuencia, hora y zona horaria, `notifyOnlyOnChanges`, `notifyEmails`, `notifyClientUsers` y un `scope`: `{ "all": true }` o filtros (`thirdPartyTypes`, `sectors`, `countries`, `riskLevels`, `personTypes`; dentro de un filtro basta uno de los valores, entre filtros deben cumplirse todos; el nivel de riesgo es el de la última búsqueda). Una programación nueva notifica **siempre** (`notifyOnlyOnChanges = false`) y precarga el correo de quien la crea: al terminar cada revisión llega un correo aunque no haya cambios, con el nombre y el alcance de la programación en el asunto y el cuerpo. La migración convirtió la configuración anterior de cada cliente en la programación «General»; `GET/PUT /monitoring/settings` siguen funcionando sobre ella. El servicio en segundo plano toma la programación vencida más atrasada de cada cliente (una corrida abierta por cliente, así que se encolan) y cada corrida guarda `scheduleId`, `scheduleName` y `scope`; `GET /monitoring/runs?scheduleId=` filtra. **Sin doble revisión:** en una corrida programada se omiten los proveedores que otra corrida del cliente ya revisó en los últimos `Radar:Monitoring:DedupeWindowMinutes` (60). `POST /monitoring/runs` sigue revisando toda la cartera; `POST /monitoring/schedules/{id}/run` solo el alcance de esa programación, con pausa manual propia por programación.
- **Corridas.** Un servicio en segundo plano (`Radar:Monitoring:Enabled`) busca los clientes vencidos y crea una búsqueda por proveedor por el mismo camino que `POST /suppliers/screenings` (`Refresh`). La ventana de la corrida es única por cliente, así que dos instancias o dos ciclos no la duplican. `POST /monitoring/runs` lanza una a mano: `409 MONITORING_RUN_IN_PROGRESS` si hay una abierta y `429 MONITORING_RUN_TOO_SOON` dentro de `Radar:Monitoring:ManualRunCooldownMinutes`; con el límite por cliente activo, también `429 RATE_LIMITED` (ver [Rendimiento y capacidad](#rendimiento-y-capacidad)). Por defecto la petición crea las búsquedas y responde con la corrida en `Running`; con `Radar:Monitoring:LaunchInBackground = true` solo la reclama y responde con ella en `Starting`, y el servicio en segundo plano la lanza (al momento en la misma instancia, o en el siguiente ciclo de otra), sin depender de que el cliente siga conectado. **Liberación a ritmo (ADR 0011, paso 4):** con `Radar:Monitoring:PacedRelease = true`, la corrida registra a todos sus proveedores, pero solo crea las búsquedas del primer bloque: un cliente tiene como máximo `MaxOpenScreeningsPerTenant` (10) búsquedas de monitoreo abiertas (pendientes o en curso). En cada ciclo, el servicio en segundo plano libera el siguiente bloque si el cliente tiene cupos libres, y cierra la corrida cuando todo lo liberado terminó. Cada cliente tiene su propio cupo. Varias instancias no duplican un bloque: se libera con un bloqueo por cliente (`sp_getapplock`). Así, una corrida de 1 000 proveedores dura horas (unas 3 h con la capacidad medida en QA), pero no encola 22 000 fuentes de una vez ni frena a los demás clientes. `suppliersTotal` cuenta todos los proveedores registrados; los que aún no se liberan figuran como `Pending` sin `screeningId`.
- **Cambios por proveedor (`kind`).** `NewFindings` (no tenía hallazgos y ahora sí), `Changed` (hallazgos nuevos, resueltos o de mayor severidad), `Unchanged`, `Baseline` (primera búsqueda: no hay con qué comparar) y `Failed`. Se comparan los hallazgos de la búsqueda completada contra los de la anterior, por fuente y huella.
- **Notificaciones.** Al cerrar la corrida se guarda una notificación `monitoring.run.completed` para el portal (campana y página). Si la aplicación tiene `webhook_url`, se envían además, firmadas y con los mismos reintentos, `monitoring.run.completed` y un `supplier.findings.changed` por proveedor con cambios (hasta `MaxSupplierEventsPerRun`). Ambas son eventos aditivos; en los webhooks de monitoreo `screeningId` no aplica. El correo es un tercer canal, descrito en [Correo](#correo).
- **Configuración del servicio (`Radar:Monitoring`).**

| Clave | Por defecto | Qué controla |
| --- | --- | --- |
| `Enabled` | `true` | Interruptor del servicio |
| `IntervalSeconds` | 60 | Cada cuánto busca corridas vencidas y cierra las terminadas |
| `RunTimeoutMinutes` | 120 | Pasado este plazo la corrida se cierra y las búsquedas pendientes cuentan como fallidas. Con `PacedRelease` se cuenta desde la última búsqueda liberada o terminada, no desde el inicio |
| `StartingStaleMinutes` | 5 | Cuándo se retoma una corrida que quedó a medio lanzar |
| `LaunchInBackground` | `false` | `true`: «ejecutar ahora» solo reclama la corrida y responde con ella en `Starting`; el servicio la lanza en segundo plano (requiere al menos una instancia con `Enabled = true`) |
| `PacedRelease` | `false` | `true`: la corrida libera sus proveedores por bloques, al ritmo del cliente (ver «Corridas») |
| `MaxOpenScreeningsPerTenant` | 10 | Con `PacedRelease`, búsquedas de monitoreo abiertas por cliente a la vez |
| `ManualRunCooldownMinutes` | 15 | Espera mínima entre corridas manuales |
| `MaxSuppliersPerRun` | 1000 | Proveedores por corrida |
| `MaxSupplierEventsPerRun` | 50 | Eventos `supplier.findings.changed` por corrida |
| `MaxSuppliersInSummary` | 10 | Proveedores listados en el resumen |

### Correo

Antes de esta versión las notificaciones solo existían en el portal y por webhook firmado: **no se enviaba ningún correo**. Ahora hay un canal de correo detrás de `INotificationChannel`, **apagado por defecto** hasta que se configure `Radar:Email`.

- **Quién recibe.** La lista `notifyEmails` de `PUT /monitoring/settings` (válidas, sin repetir, hasta `Radar:Email:MaxRecipients`; si no, `400 INVALID_FIELD`) y, con `notifyClientUsers: true`, los usuarios activos con rol `Client` vinculados al cliente. `GET` devuelve además `emailEnabled` (si la instalación puede enviar correo), `emailStatus` (el motivo: `Ready`, `NoRecipients`, `FileProvider`, `NotEnabled`, `UnknownProvider`, `MissingFromAddress`, `MissingApiKey` o `MissingPortalBaseUrl`) y `emailMissingSettings` (nombres de variables que faltan, nunca valores). Cada corrida de `GET /monitoring/runs` trae `emailsTotal`, `emailsSent`, `emailsPending` y `emailsFailed`.
- **Cuándo se envía.** Solo si el canal está configurado **y** hay destinatarios (`notifyEmails` o `notifyClientUsers`), y la corrida cierra con algo que contar; con «Notificar cuando: solo cuando hay cambios» (`notifyOnlyOnChanges: true`) no se envía nada si no hay hallazgos nuevos, cambios ni fallos, mientras que «Siempre» envía el resumen en cada corrida. El administrador no recibe correo si no está en `notifyEmails`. El envío lo hace la **API** (`EmailDispatcher`); el worker no envía correo.
- **Contenido.** En español, HTML y texto equivalentes, con texto de vista previa y sin imágenes ni seguimiento: asunto con la cantidad de terceros con novedades, origen (manual o programada) y programación, conteos de la revisión y nombres de los terceros con novedades. El botón «Ver la revisión en Radar» abre la revisión en Monitoreo (`<PortalBaseUrl>/monitoreo?corrida=<id>&cliente=<código>`; el portal selecciona ese cliente si el usuario tiene acceso) y cada tercero enlaza a su búsqueda (`/busquedas/<id>?cliente=<código>`). No incluye el detalle de los hallazgos. El correo de prueba indica la dirección del portal a la que apuntan los enlaces.
- **Entrega.** Cada correo se guarda en `email_deliveries` en la misma transacción que cierra la corrida (uno por destinatario y corrida, sin duplicados). `EmailDispatcher` los envía con reintentos y espera creciente (la misma política que los webhooks), y varias instancias no se pisan: reclaman filas con un arrendamiento en `next_attempt_at`. Estados: `Pending`, `Sent`, `Failed`. La entrega es al menos una vez.
- **Proveedores.** `SendGrid` (API HTTP v3, sin paquetes nuevos) y `File` (escribe cada correo como `.eml` en `DropDirectory`, sin credenciales, para desarrollo).
- **Entregabilidad.** Para que el correo llegue a la bandeja de entrada (y no a «Correo no deseado», donde Outlook desactiva enlaces, formato y adjuntos), el dominio de `FromAddress` debe estar autenticado en SendGrid (SPF, DKIM y DMARC alineados). El procedimiento para QA y producción está en [`docs/runbooks/correo-entregabilidad.md`](docs/runbooks/correo-entregabilidad.md).

| Clave `Radar:Email` | Por defecto | Qué controla |
| --- | --- | --- |
| `Enabled` | `false` | Interruptor del canal |
| `Provider` | `File` | `SendGrid` o `File` |
| `FromAddress` | (vacío) | Remitente. Con SendGrid debe ser un remitente o dominio verificado |
| `FromName` | `EY Radar` | Nombre del remitente |
| `SendGridApiKey` | (vacío) | Clave de API de SendGrid. **Secreto**: variable `Radar__Email__SendGridApiKey` o Key Vault, nunca en el repositorio |
| `PortalBaseUrl` | `http://localhost:4300` | URL pública del portal para los enlaces, con su prefijo de ruta; con `SendGrid` debe ser `https` y no `localhost` |
| `UserNotifications` | `false` | Correos a usuarios del portal: la invitación al crear un usuario y el aviso de cuenta activa en su primer inicio de sesión (una sola vez). Necesita además el canal configurado; apagado no se encola nada |
| `DropDirectory` | `emails` | Carpeta del proveedor `File` |
| `MaxRecipients` | 20 | Destinatarios por cliente |
| `PollIntervalSeconds`, `TimeoutSeconds`, `MaxAttempts`, `BatchSize` | 5, 20, 6, 20 | Ritmo del despachador, plazo del proveedor, intentos y lote |

**Diagnóstico.** La pantalla de Monitoreo muestra el motivo exacto por el que no se envía correo y el botón «Enviar correo de prueba» (`POST /monitoring/email-test`). Con el proveedor `File` (el valor por defecto) el canal figura como configurado, pero los correos se guardan como archivos y **no salen**: en QA hay que fijar `Provider=SendGrid`.

**APP_ENV_API para correo** (solo el contenedor `api` lo lee; el worker no necesita nada de correo). Estas líneas **se añaden** a las que `APP_ENV_API` ya tiene ([Despliegue (QA)](#despliegue-qa)): GitHub no muestra el valor de un secreto y al guardarlo lo reemplaza entero, así que hay que pegar el contenido completo (las líneas base más las de correo). Si se guardan solo estas cinco, la API pierde la cadena de conexión y las `Jwt__*` y no arranca. Los nombres llevan **doble guion bajo** y las líneas son `CLAVE=valor` sin comillas:

```text
Radar__Email__Enabled=true
Radar__Email__Provider=SendGrid
Radar__Email__FromAddress=<remitente-verificado>
Radar__Email__SendGridApiKey=<clave-de-sendgrid>
Radar__Email__PortalBaseUrl=<url-publica-del-portal>
```

Los secretos del environment `qa` **se leen solo al desplegar**: tras editar `APP_ENV_API` hay que volver a desplegar la API (nuevo merge a `main` o el workflow `deploy.yml` manual); el log del despliegue lista `APP_ENV keys loaded: …` y ahí debe aparecer cada `Radar__Email__*`.

**Lo que debes aportar para enviar correo real:** una clave de API de SendGrid con permiso *Mail Send* y un remitente (o dominio) verificado en SendGrid. Con eso: `Radar:Email:Enabled=true`, `Provider=SendGrid`, `FromAddress`, `SendGridApiKey` y `PortalBaseUrl`. Detalle en el [ADR 0007](docs/adr/0007-roles-cliente-y-correo.md).

## Vistas de reporte (Power BI)

Los tableros de Power BI no leen las tablas de `radar`: leen un contrato propio, las vistas `reporting.v1_*` ([ADR 0010](docs/adr/0010-tableros-power-bi.md)). Las crea la migración `reporting_views_v1`, que necesita permiso para crear un rol y otorgar `SELECT` sobre un esquema (la identidad que migra debe tenerlo, por ejemplo `db_owner`); si no lo tiene, el script falla antes de crear nada y puede reintentarse (también es re-ejecutable tras un fallo parcial).

| Vista | Contenido |
| --- | --- |
| `v1_dim_tenant`, `v1_dim_application`, `v1_dim_source` | Clientes, aplicaciones por cliente y fuentes (código, nombre, categoría, país) |
| `v1_dim_supplier` | Terceros: tipo, sector, país, estado y resumen de su última búsqueda |
| `v1_dim_schedule` | Programaciones de monitoreo, incluidas las borradas (`deleted_at`) |
| `v1_dim_tenant_user` | Usuarios por cliente: los vinculados en el portal y los que hicieron búsquedas en él |
| `v1_fact_screenings` | Búsquedas: origen (`Manual`/`Automatic`), solicitante, estado y fechas |
| `v1_fact_source_results` | Una fila por búsqueda y fuente: si hubo coincidencias y cuántas |
| `v1_fact_findings` | Hallazgos por búsqueda: tipo, categoría de riesgo y severidad |
| `v1_fact_monitoring_runs` | Corridas de monitoreo con su frecuencia y contadores |
| `v1_fact_monitoring_windows` | Ventanas esperadas por programación: `Executed` o `Missed`, su corrida y el retraso en segundos |
| `v1_fact_monitoring_coverage` | Una fila por corrida y tercero: revisado (`outcome` = tipo de cambio) o no revisado (`Covered`, `OverLimit`) |

- **Estrella y `tenant_id`.** Hechos y dimensiones de cliente llevan `tenant_id`; la seguridad por fila de Power BI filtra por esa columna. La dimensión de fechas se arma en el modelo de Power BI. La evolución del riesgo en el tiempo sigue fuera de alcance.
- **Minimización.** No hay datos de personas naturales: un tercero `Person` tiene `display_name` en `NULL`, y ninguna vista expone documentos, correos, nombres coincidentes, descripciones, URL, resúmenes ni `payload`. Las coincidencias son conteos y categorías.
- **Solicitante.** `requester_type` es `User` si `requested_by` es el correo de un usuario (`requester_user_id` trae su id), `Monitoring` si el origen es `Automatic` y no es un usuario, e `Integration` en el resto (`requester_application_id` trae la aplicación cuyo código es `requested_by`). `v1_dim_tenant_user.display_name` es dato personal, pendiente de la política WP-31: en Power BI se puede ocultar por rol con seguridad a nivel de objeto.
- **Acceso.** El rol de base de datos `radar_reporting_reader` tiene solo `SELECT` sobre el esquema `reporting` (las vistas leen `radar` por encadenamiento de propiedad). Los inicios de sesión se asignan fuera del repositorio.
- **Versionado.** Las columnas de `v1_*` no cambian: un cambio incompatible crea vistas `v2_*` y conserva las `v1_*`. `ReportingContractTests` fija la lista exacta de columnas.
- **Tableros en el portal.** El menú **Análisis › Tableros** (`/tableros`) muestra hoy las [maquetas](docs/design/power-bi/README.md) con datos ficticios; la [puesta en marcha](docs/design/power-bi/puesta-en-marcha.md) describe cómo sustituirlas por los informes reales.

## Administración

La administración se hace por Swagger, en los endpoints `admin/*`.

**Roles del portal.** `Admin` y `Operator` son personal de EY: ven todos los clientes y eligen con cuál trabajar. `Client` es una persona de la empresa cliente: se vincula a uno o más clientes (`tenants` en `POST/PUT /admin/users`, obligatorio para este rol; tabla `portal_user_tenants`), solo puede usar esos clientes (otro `X-Radar-Tenant` da `403 TENANT_NOT_ALLOWED`), no accede a `admin/*` y tiene las fuentes en solo lectura (`PUT /tenant/sources` da 403 y `GET /sources` solo trae las asignadas). Las fuentes de cada cliente las define siempre un administrador.

**Crear un cliente y vincularlo a la aplicación local:**

```http
POST /api/v1/admin/tenants
{ "code": "demo-c", "name": "Cliente de demostración C" }

PUT /api/v1/admin/applications/radar-dev-local/tenants
{ "tenants": ["demo-a", "demo-b", "demo-c"] }
```

`PUT …/tenants` reemplaza la lista completa, así que incluye siempre los clientes que la aplicación ya tenía. Quitar un cliente de la
lista borra también sus fuentes en esa aplicación.

**Elegir las fuentes del nuevo cliente:**

```http
PUT /api/v1/admin/applications/ihub-ai/tenants/demo-c/sources
{ "sources": ["OFAC", "ONU"] }
```

**Ajustar una fuente:**

```http
PATCH /api/v1/admin/sources/AM
{ "cacheTtlHours": 0 }
```

- **Qué aplica sin reiniciar:** los cambios de `description`, `isActive`, `cacheTtlHours`, `timeoutSeconds` y `settings`
  valen para las búsquedas nuevas. Para `maxConcurrency` reinicia el worker, porque lo toma la primera vez que usa la
  fuente.
- **`settings` reemplaza el objeto completo.** Antes de cambiarlo, copia el actual desde `GET /api/v1/admin/sources/AM`.
  Los secretos (`password`, `clientSecret`, tokens…) salen como `********`; si los devuelves tal cual, se conserva el
  valor guardado. Las URLs solo pueden apuntar a hosts que la fuente ya usa o que estén en `Radar:Sources:AllowedHosts`,
  y nunca a IPs privadas o reservadas.
- **Las direcciones viven en `settings`.** Cada fuente .NET que consulta una dirección fija la trae sembrada en `settings`
  (`listUrl`, `detailsUrl`, `pageUrl`, `baseUrl`, `endpoint`…, con el mismo valor que el scraper usa si falta la clave), así
  que se cambia con `PATCH` sin publicar una versión. La migración `V20261222090000__seed_source_urls.sql` no pisa una
  clave que ya tenga valor, y una prueba de arquitectura exige que el catálogo `SourceUrlDefaults` y la migración coincidan
  y que todo `*Url` que lee un scraper esté sembrado. La copia de la lista que guardan los scrapers de listas se indexa por
  dirección: al cambiar `listUrl` la siguiente búsqueda descarga la nueva sin esperar el TTL. INTERPOL (Python) y los
  `feeds` de SEC quedan fuera por ahora.
- **No actives PJ todavía.** Su worker Python es de la segunda etapa y sus búsquedas quedarían en `Running` hasta
  expirar.
- **INTERPOL está inactiva (WP-12, D-1).** Es del perfil `Python` y CD no despliega el worker Python, así que no se
  ofrece en el catálogo, no se puede asignar a un cliente (`SOURCE_NOT_AVAILABLE`), pedirla da `SOURCE_NOT_ENABLED` y
  no se publica ninguna solicitud al tópico `python`. La migración `V20261205000100__deactivate_interpol.sql` la
  desactiva y una prueba de arquitectura falla si una fuente activa usa un perfil sin consumidor desplegado. **Para
  reactivarla** (después de WP-08, con el worker Python desplegado y medido): `PATCH /api/v1/admin/sources/INTERPOL`
  con `{"isActive": true}` y volver a asignarla a los clientes; si el perfil `Python` pasa a tener consumidor,
  agrégalo a la lista de perfiles desplegados en `SourceCatalogTests`.

### Alias del tipo de sujeto

Radar solo entiende `Company` y `Person` como `type` del sujeto, pero cada integrador habla su propio vocabulario
(`Persona Natural`, `Persona Jurídica`, `PERSONA_JURIDICA`…). Un administrador de EY mantiene una lista **global** de alias
(una para todas las aplicaciones y clientes), cada uno asociado a un único tipo, y Radar los traduce **solo en el borde**:
cuando lee el cuerpo de la petición. Servicios, base de datos, Kafka, webhooks y respuestas siguen viendo y emitiendo
siempre `Company` o `Person`.

```http
POST /api/v1/admin/subject-type-aliases
{ "alias": "Persona Jurídica", "type": "Company" }

POST /api/v1/screenings
{ "subject": { "name": "Acme SAC", "type": "persona_juridica", "country": "PE" } }   # se guarda y se devuelve como Company
```

- **Normalización.** El valor recibido y cada alias se comparan por una clave: sin diacríticos, en minúsculas y sin
  ningún carácter que no sea letra o dígito. Por eso `Persona Jurídica`, `persona juridica`, `PERSONA_JURIDICA`,
  `Persona-Jurídica` y `PersonaJuridica` son el mismo alias (`personajuridica`).
- **Reservados.** `Company` y `Person` se aceptan siempre (sin distinguir mayúsculas) y no pueden registrarse como alias.
  Dos alias con la misma clave normalizada son un conflicto.
- **Dónde aplica.** Todo `type` de tipo sujeto en el cuerpo de una petición (`subject.type` de las búsquedas, `type` de los
  proveedores). No aplica a query strings, mensajes Kafka, respuestas ni a la importación de Excel. Un valor desconocido
  sigue dando 400, ahora con el mensaje «Use Company, Person or one of the configured aliases».
- **Sin interruptor.** La lista empieza vacía: con ella vacía el comportamiento es idéntico al anterior. Cada instancia de
  la API guarda los alias en memoria y los recarga cada 60 s; la instancia que recibe una escritura los recarga al instante.
- **Endpoints.** `GET /admin/subject-type-aliases` (paginado; orden `alias`, `type` o `createdAt`; filtro `?type=Company|Person`),
  `POST` (201 con `Location`), `PUT /admin/subject-type-aliases/{id}` (200) y `DELETE` (204). Cada alias se devuelve como
  `{ "id", "alias", "normalizedAlias", "type", "createdAt", "updatedAt" }`. Errores: `400 SUBJECT_TYPE_ALIAS_INVALID`
  (vacío, de más de 100 caracteres, sin letras ni dígitos, reservado o sin `type`), `404 SUBJECT_TYPE_ALIAS_NOT_FOUND` y
  `409 SUBJECT_TYPE_ALIAS_EXISTS` (el `detail` nombra el alias que ya lo cubre).

## Webhooks

Cuando una búsqueda termina, Radar avisa a la aplicación que la creó, si esa aplicación tiene `webhookUrl`.

```http
POST {webhookUrl}
Content-Type: application/json; charset=utf-8
User-Agent: Radar-Webhooks/1.0
X-Radar-Event: screening.completed | screening.cancelled | screening.expired
X-Radar-Delivery: <id de la entrega; es el mismo en cada reintento>
X-Radar-Timestamp: <segundos Unix>
X-Radar-Signature: sha256=<hex en minúsculas del HMAC-SHA256>[,sha256=<hex con el secreto anterior>]
X-Radar-Key-Id: <8 hex por secreto firmante, separados por coma>
```

```json
{
  "version": 1,
  "id": "<id de la entrega>",
  "type": "screening.completed",
  "occurredAt": "2026-12-01T15:04:05+00:00",
  "tenant": "demo-a",
  "data": {
    "screeningId": "<id de la búsqueda>",
    "externalReference": "caso-123",
    "status": "Completed",
    "summary": {
      "searches": 4,
      "completed": 4,
      "failed": 0,
      "cancelled": 0,
      "skipped": 0,
      "expired": 0,
      "withMatches": 1,
      "riskLevel": "Low",
      "notApplicable": 0
    },
    "links": {
      "self": "https://radar.ejemplo.com/api/v1/screenings/<id>",
      "results": "https://radar.ejemplo.com/api/v1/screenings/<id>/results"
    }
  }
}
```

Los valores de `summary` y `links` son ilustrativos. El contrato está en
[`contracts/webhooks/screening-event.v1.schema.json`](contracts/webhooks/screening-event.v1.schema.json) y las pruebas
fallan si el cuerpo se aparta de él. `version` solo sube con cambios incompatibles.

- **Tipo de evento.** `screening.completed` es el normal. `screening.cancelled` indica que alguna búsqueda se canceló
  (`summary.cancelled`) y `screening.expired` que alguna expiró sin cancelaciones (`summary.expired`).

- **La firma** es `sha256=` seguido del HMAC-SHA256 en hexadecimal, en minúsculas. Se calcula con el secreto de la
  aplicación sobre `"{X-Radar-Timestamp}.{cuerpo}"`, con el cuerpo exacto que recibiste.
- **Respuesta.** Responde 2xx en menos de 10 segundos. Si no, Radar vuelve a intentarlo, hasta 8 intentos en total, con
  una espera que empieza en 5 segundos, se duplica en cada intento y llega como máximo a 1 hora.
- **Reintentos.** Un `410 Gone` es definitivo: Radar deja de intentar. Un `429` o `503` con `Retry-After` se respeta (hasta
  1 hora) y la espera lleva una variación aleatoria de ±20 % para que las entregas que fallaron juntas no vuelvan
  juntas. Las aplicaciones se entregan en paralelo: una lenta no retrasa a las demás. Las que agotan los intentos quedan
  `Failed` y un administrador las ve en `GET /admin/webhook-deliveries` y las reintenta con `.../replay`.
- **Duplicados.** La entrega es *at-least-once*: descarta los repetidos por `X-Radar-Delivery`.
- **Validación.** Rechaza las firmas que no coinciden y los timestamps con más de 5 minutos de diferencia.
- **Detalle.** Para el detalle, llama a los `links`, que son absolutos cuando `Radar:Webhooks:PublicBaseUrl` está
  configurada (obligatoria en QA y producción; sin ella quedan relativos).
- **Rotación de secretos.** Durante la rotación llegan dos firmas en `X-Radar-Signature`, separadas por coma: acepta el
  evento si alguna coincide. Ver [`docs/runbooks/webhook-secret-rotation.md`](docs/runbooks/webhook-secret-rotation.md).
- **URL.** Debe ser `https` hacia un host público. Radar rechaza IPs privadas, loopback, link-local, metadatos de la nube
  y las formas IPv6 equivalentes (mapeadas, NAT64, 6to4), tanto al registrar la URL como en cada conexión (resuelve el DNS
  una sola vez y se conecta a esa IP, así que un cambio de DNS no la salta). No sigue redirecciones. Solo en local
  (`Radar:Webhooks:AllowLocalReceivers`, activo en `appsettings.Development.json`) se permite `http` hacia `localhost`.
- **Secreto.** No se guarda en la base. La aplicación tiene un `webhookSecretRef`, y el valor se configura en
  `Radar:Webhooks:Secrets:{webhookSecretRef}`. Mientras falte, la entrega se reintenta.

Para verificar la firma en C#:

```csharp
static bool IsValid(string secret, string timestamp, string body, string? signature)
{
    if (signature is null
        || !long.TryParse(timestamp, out var seconds)
        || Math.Abs(DateTimeOffset.UtcNow.ToUnixTimeSeconds() - seconds) > 300)
    {
        return false;
    }

    var hash = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes($"{timestamp}.{body}"));
    var expected = Encoding.ASCII.GetBytes("sha256=" + Convert.ToHexString(hash).ToLowerInvariant());
    return signature.Split(',', StringSplitOptions.TrimEntries)
        .Any(candidate => CryptographicOperations.FixedTimeEquals(expected, Encoding.ASCII.GetBytes(candidate)));
}
```

### Probar el webhook en local

1. Define el secreto en `.env` y reinicia la API:

   ```dotenv
   Radar__Webhooks__Secrets__radar-dev-local=un-secreto-largo-y-aleatorio
   ```

2. Levanta un receptor de prueba en otra terminal. Imprime cada evento y responde 204; se detiene con `Ctrl+C`.

   ```powershell
   $listener = [System.Net.HttpListener]::new()
   $listener.Prefixes.Add('http://localhost:5299/')
   $listener.Start()
   try {
       while ($true) {
           $pending = $listener.GetContextAsync()
           while (-not $pending.Wait(500)) { }
           $context = $pending.Result
           $reader = New-Object System.IO.StreamReader($context.Request.InputStream, [System.Text.Encoding]::UTF8)
           Write-Host ($context.Request.Headers['X-Radar-Event'] + ' ' + $context.Request.Headers['X-Radar-Signature'])
           Write-Host $reader.ReadToEnd()
           $context.Response.StatusCode = 204
           $context.Response.Close()
       }
   }
   finally {
       $listener.Stop()
   }
   ```

3. Apunta la aplicación local al receptor:

   ```http
   PATCH /api/v1/admin/applications/radar-dev-local
   { "webhookUrl": "http://localhost:5299/radar" }
   ```

4. Crea una búsqueda. Cuando termine, el receptor imprime el evento. Cada entrega, con su estado, sus intentos y su
   último error, queda en `radar.webhook_deliveries`.

Para apagar el webhook, manda `{ "webhookUrl": "" }`.

## Medios adversos

AM no usa palabras clave fijas. Primero busca amplio por el nombre del sujeto y después clasifica cada nota por su
significado.

1. **Búsqueda.** Busca el nombre en Bing y Google Noticias (RSS; `settings.providers`, `settings.googleBaseUrl`), con
   deduplicación entre proveedores y consultas `site:gob.pe` para Perú, en las ediciones de `settings.editions`. Hoy usa `es-PE` para
   sujetos de Perú y `en-US` para todos.
   - Las empresas se buscan entre comillas y sin la forma societaria.
   - Las personas se buscan sin comillas, porque la prensa no siempre escribe los nombres en el mismo orden.
   - **Por fechas.** Google Noticias devuelve como mucho unas 100 notas por consulta, casi todas recientes. Por eso cada
     consulta de Google se repite por ventana de `googleWindowDays` días (92 por defecto; como mucho 12 ventanas) dentro de
     `lookbackDays` (365 por defecto), con `after:` y `before:`. Para un año son 4 consultas por cada una de antes.
     `googleWindowDays: 0` vuelve a una sola consulta sin fechas. Bing no admite un rango arbitrario: se pagina como antes
     y se filtra por fecha al leer.
2. **Lectura.** Descarga cada nota, hasta `maxArticles` y dentro de `lookbackDays`, y se queda solo con los fragmentos
   que mencionan al sujeto. Las notas que lo mencionan se toman por turnos de cada ventana (la más reciente primero y
   las sin fecha al final), para que el tope no se llene solo con las últimas semanas.
   - Si la nota no lo menciona, la descarta sin clasificarla (`subject_not_mentioned`).
   - Si la página no se puede descargar (muro de pago, anti-bot), usa el extracto del RSS.
3. **Clasificación.** Clasifica cada nota con `IRiskClassifier`, hasta `maxClassifications`, en el mismo orden por
   turnos de ventana; el resto queda como `classification_limit`.
4. **Hallazgos.** Cada nota que trata del sujeto, es adversa y tiene `relevance` mayor o igual a `minRelevance` es un
   hecho; un hecho da un hallazgo por categoría, hasta `maxFindings` hechos. Un mismo hecho se cuenta una vez
   (ADR 0015): las notas con la misma URL canónica, o el mismo título normalizado con fechas a ±2 días, son un solo
   hecho que conserva todas las URL y todas las categorías, y `MatchCount` cuenta hechos distintos. El payload agrega
   `conductCount` y `governmentLinkCount` (hechos cuyas categorías son solo `GovernmentPepLinks`), `facts` con las URL
   de cada hecho; `adverseCount` sigue siendo el total de hechos. GOBPE aplica la misma regla: mismo título normalizado
   y misma fecha de publicación son un hecho, aunque lo publiquen varias entidades.
5. **Evidencias.** Se guarda una constancia de la búsqueda, con todas las notas revisadas y descartadas, y la página de
   cada nota adversa.
6. **Resultado parcial.** Si falla alguna consulta de un proveedor (por ejemplo, Google Noticias responde 429 o 503) y
   otra responde, la búsqueda termina igual, pero el `payload` lleva `isPartial: true` y el `errorCode` de cada edición
   que no devolvió nada. El resumen y la constancia lo dicen: «0 notas adversas» no es concluyente. Si fallan todas, la
   búsqueda falla con `RateLimited` o `SourceUnavailable`, como antes.
7. **Ritmo y pausa por proveedor (opcional).** Con `Radar:Sources:NewsThrottling:Enabled` (apagada por defecto), todas
   las peticiones del cliente `radar-sources` a Google Noticias y Bing pasan por un turno por host, compartido por todas
   las búsquedas del worker. Incluye las que resuelven los enlaces de Google (2 por nota). Tras `BreakAfter` respuestas
   seguidas con 429 o 503, el host queda en pausa `BreakSeconds` (o lo que pida `Retry-After`, si es más), y sus
   consultas fallan con `RateLimited` sin salir del worker. La búsqueda queda parcial (punto 6) o se reintenta, si
   fallaron todas. Una petición que no consigue turno en `MaxWaitSeconds` también falla con `RateLimited`; si es la
   resolución de un enlace, la nota se queda con su título.

   | Opción (`Radar:Sources:NewsThrottling:*`) | Por defecto | Qué hace |
   | --- | --- | --- |
   | `Enabled` | `false` | Activa el ritmo y la pausa. |
   | `GoogleHost` / `BingHost` | `news.google.com` / `www.bing.com` | Hosts a los que se aplica. |
   | `GoogleRequestsPerMinute` | `120` | Peticiones por minuto a Google, en todo el worker. `0`: sin ritmo, solo pausa. |
   | `BingRequestsPerMinute` | `0` | Igual para Bing. |
   | `MaxWaitSeconds` | `10` | Espera máxima por un turno. |
   | `BreakAfter` | `3` | Respuestas 429/503 seguidas que abren la pausa. |
   | `BreakSeconds` | `60` | Duración mínima de la pausa. |

   Coste: con 120 por minuto, resolver 60 enlaces de Google (unas 120 peticiones) lleva cerca de un minuto por búsqueda,
   y en una ráfaga muchas notas se quedan sin enlace resuelto. A cambio, el worker deja de insistir cuando Google ya lo
   está rechazando. En el contenedor: `Radar__Sources__NewsThrottling__Enabled=true`.

### Clasificadores

| Versión | Cómo clasifica | Cuándo se usa |
| --- | --- | --- |
| `taxonomy-v2` | Busca, en los fragmentos que mencionan al sujeto, los términos de cada categoría (`risk_terms`, con sinónimos por idioma). No usa IA y no tiene costo. Una mera mención (incluidos los discursos del sujeto sobre el delito, como «cero tolerancia» o «lucha contra») limita a Baja la severidad de las categorías de conducta, y solo estas son adversas: los vínculos con el gobierno, el litigio y «otros» quedan como hallazgos, no adversos. Sustituye a `taxonomy-v1` (ADR 0015). | Por defecto. |
| `foundry-v1` | Usa un despliegue de modelo en Azure AI Foundry con *structured output*. Decide si la nota trata del sujeto y si es adversa, y asigna categorías con su severidad y su criterio del Mapeo (por ejemplo, `7(c)`), el involucramiento, un resumen y una cita textual. | Cuando configuras el endpoint. Si una llamada falla, esa nota se clasifica con `taxonomy-v2` y el motivo queda en `fallbackReason`. |

- **Contrato del clasificador.** Recibe el sujeto, la nota (título, medio, fecha, URL y solo los fragmentos que mencionan
  al sujeto) y las categorías. Devuelve:
  - `isAboutSubject`, `relevance` (de 0 a 1) e `isAdverse`;
  - `categories[{code, severity}]`;
  - `involvement`: `Accused`, `Investigated`, `Sentenced`, `Victim` o `Mentioned`;
  - `summary` y `evidenceQuote`.
- **Versión en cada hallazgo.** Cada hallazgo guarda `classifierVersion`.
- **Taxonomía en la base.** Está en `risk_categories` y `risk_terms`. La API la manda en el mensaje de cada búsqueda de
  AM, así que un cambio aplica a la búsqueda siguiente. No tiene endpoints: los términos nuevos se agregan con un script
  de migración.

| # | Código | Categoría | Severidad por defecto |
| --- | --- | --- | --- |
| 1 | `SanctionsLists` | Menciones en listas de sancionados, listas restrictivas y objetivos de acción global | `High` |
| 2 | `RegulatoryNonCompliance` | Incumplimiento regulatorio (SEC, PCAOB, SAT) | `Medium` |
| 3 | `OpaqueOwnership` | Estructura accionaria difusa, incapacidad de identificar beneficiarios finales | `Medium` |
| 4 | `Litigation` | Litigios en materia penal, fiscal o administrativa | `Medium` |
| 5 | `GovernmentPepLinks` | Vínculos con gobierno y PEP | `Low` |
| 6 | `GovernmentSanctioned` | Personas y entidades sancionadas y excluidas por el gobierno | `Medium` |
| 7 | `CorruptionFraud` | Corrupción, soborno (ABC) o fraude | `Medium` |
| 8 | `MoneyLaundering` | Lavado de dinero (AML) | `Medium` |
| 9 | `FinancialIrregularities` | Irregularidades financieras, bancarrota e insolvencia | `Medium` |
| 10 | `TerrorismOrganizedCrime` | Terrorismo, narcotráfico y crimen organizado | `High` |
| 11 | `CyberPrivacy` | Seguridad cibernética y privacidad de datos | `Low` |
| 12 | `Environmental` | Medio ambiente y sostenibilidad | `Low` |
| 13 | `Antitrust` | Prácticas monopólicas, cartel o dumping | `Low` |
| 14 | `OtherAdverse` | Información potencialmente adversa y otros asuntos | `Low` |

### Activar Azure AI Foundry

1. **Credenciales.** Inicia sesión con `az login`, con una cuenta que tenga el rol **Foundry User** en la cuenta de
   Foundry.
2. **Red.** Sal por la VPN de EY (Zscaler) o agrega tu IP en `allowed_ip_ranges` de `fv-platform-iac`. Las IP que se
   agregan en el portal se pierden en el siguiente `apply`.
3. **Configuración.** En `.env`, descomenta estas líneas:

   ```dotenv
   Radar__Classification__Foundry__Enabled=true
   Radar__Classification__Foundry__Endpoint=https://account.cognitiveservices.azure.com/
   Radar__Classification__Foundry__Deployment=radar
   ```

4. **Reinicio.** Reinicia el worker, que elige el clasificador al arrancar.
5. **Caché.** Ojo con la caché de AM (72 horas por cliente): los resultados anteriores siguen con `taxonomy-v1` (la versión forma parte de la clave de reutilización, así que no se reutilizan como `taxonomy-v2`). Para
   comparar, busca otro sujeto o baja la caché temporalmente con `PATCH /api/v1/admin/sources/AM` y
   `{ "cacheTtlHours": 0 }`.

Para medir `foundry-v1` contra el despliegue real, corre la evaluación con los casos de
`tests/Radar.UnitTests/Fixtures/foundry-v1-cases.json`:

```powershell
$env:RADAR_FOUNDRY_EVAL = '1'
$env:Radar__Classification__Foundry__Enabled = 'true'
$env:Radar__Classification__Foundry__Endpoint = 'https://account.cognitiveservices.azure.com/'
$env:Radar__Classification__Foundry__Deployment = 'radar'
dotnet test tests/Radar.UnitTests --filter "FullyQualifiedName~FoundryEvalTests"
```

Si falla con 403, te falta el rol. Si falla por DNS o por timeout, el problema es la red.

## Rendimiento y capacidad

Objetivos provisionales: 20 búsquedas concurrentes y p95 < 500 ms al crear y leer. El límite max_concurrency de cada fuente es **global** (no por proceso): lo aplica el relay del outbox (Radar:Outbox:EnforceSourceConcurrency, rue;rue; [ADR 0003](docs/adr/0003-limite-global-por-fuente.md)). Las particiones se configuran con Radar:Outbox:TopicPartitions (API) y Radar:Worker:Partitions (worker; debe coincidir con las del tópico existente). Para medir en local: `.\tests\perf\Run-LocalLoad.ps1` (solo localhost). Plan, umbrales y regla de escala en [docs/performance.md](docs/performance.md).

**Límite por cliente al crear búsquedas ([ADR 0011](docs/adr/0011-patrones-de-capacidad.md), paso 4).** Con `Radar:RateLimiting:Enabled = true` (apagado por defecto), cada cliente puede crear hasta `Radar:RateLimiting:CreationsPerMinute` (60) búsquedas por minuto. Pasado el límite, la API responde `429` con el código `RATE_LIMITED` y la cabecera `Retry-After` (segundos, como máximo 60) sin crear nada.

- **Qué cuenta.** `POST /screenings` cuenta 1; `POST /suppliers/screenings` cuenta un permiso por proveedor de `supplierIds` (como máximo el límite), y `all: true` cuenta el límite entero; `POST /monitoring/runs` y `POST /monitoring/schedules/{id}/run` cuentan 1. Las lecturas y los endpoints de administración (EY) no tienen límite.
- **Cómo cuenta.** Ventana fija de un minuto por cliente, sin cola: la petición rechazada no espera. La ventana empieza con la primera búsqueda del cliente. Una petición que falla después (por ejemplo, `422`) o que repite una `Idempotency-Key` también consume su permiso; un cuerpo inválido (`400`) no.
- **Alcance.** El contador vive en memoria de cada instancia de la API: con N instancias, el límite efectivo es N veces el configurado. QA corre una sola instancia.

## Idioma del código y del contrato

Identificadores, XML docs, comentarios, logs y el texto del contrato (OpenAPI, `detail` y `errorMessage`) están en inglés; el portal los traduce al español por `code`. El español queda para el README, `docs/`, el portal (`web/`) y los literales que deben coincidir con webs de terceros. El vocabulario común está en [docs/glossary.md](docs/glossary.md).

## Agregar una fuente

> La cobertura de las fuentes pedidas (implementadas, desactivadas y su evidencia) está en [docs/sources-coverage.md](docs/sources-coverage.md).
> Para listas del mismo tipo hay scrapers parametrizables: `SocrataDatasets` (datos.gov.co), `OfacProgramScraper` (porción de la SDN por
> programa), `HtmlTableListScraper` (tabla de una página) y `SecEnforcementScraper` (RSS). Una fuente nueva de ese tipo es una fila del catálogo más
> una línea de registro, no una clase nueva. Si el sitio rechaza Chromium headless (state.gov, dea.gov), el scraper abre un contexto con
> ventana (`IBrowserProvider.NewHeadedContextAsync`); la imagen del worker lo ejecuta bajo `xvfb-run`. Instalación local de Chromium detrás de un proxy
> corporativo: `$env:NODE_OPTIONS='--use-system-ca'; python -m playwright install chromium`. Una migración posterior puede activar una fuente ya insertada con
> `UPDATE radar.sources SET is_active = 1, execution_profile = N'Http', ... WHERE code = N'X';`.

1. **Implementación.** Implementa `ISourceScraper` en `src/Radar.Sources`, con `SourceCode` y `SearchAsync`.
   - Recibe el sujeto y los `settings` de la fuente.
   - Devuelve un `SourceScrapeResult`, con el resumen, el `payload` y su `payloadSchemaVersion`, los hallazgos y las
     evidencias.
   - Los fallos conocidos se lanzan como `SourceException`, con su código.
2. **Registro.** Regístrala en `AddRadarSources`, en `src/Radar.Sources/ServiceCollectionExtensions.cs`.
3. **Catálogo.** Agrega su fila en `radar.sources` con un script nuevo en `src/Radar.Api/Resources/Db/Migration`,
   llamado `V{yyyyMMddHHmmss}__descripcion.sql`. La fila lleva:
   - el código;
   - el país (`INT` si es internacional);
   - la categoría;
   - el `execution_profile`;
   - los tipos de sujeto;
   - la caché, el timeout y la concurrencia;
   - los `settings`.
4. **Selección.** Se elige por aplicación y cliente con `PUT /api/v1/admin/applications/{code}/tenants/{tenant}/sources`.

No hacen falta tablas nuevas: el detalle va en `payload` y los hallazgos, en `findings`. Si una fuente necesita Python
(por ejemplo, por un anti-bot), su perfil es `Python` y sus búsquedas van a `radar.search.requested.python`, que
consumirá el worker Python de la segunda etapa.

## Pruebas

```powershell
dotnet build Radar.slnx
dotnet test Radar.slnx
```

- **`Radar.IntegrationTests`** levanta la API real contra SQL Server en un contenedor (Testcontainers, requiere Docker;
  puertos aleatorios): migraciones del esquema `radar`, aislamiento entre clientes y un screening completo (crear,
  recibir el resultado del worker y leerlo). Corre siempre, también en CI: no se excluye con filtros.

- **`Radar.UnitTests`** cubre las reglas sin red, con casos fijos:
  - fuentes efectivas y planificación de las búsquedas;
  - aislamiento por cliente;
  - resolución de la aplicación y del cliente;
  - estado final de la búsqueda;
  - validación del RUC y normalización del sujeto;
  - lectura de la ficha de SUNAT;
  - detección de menciones del sujeto en las notas;
  - los dos clasificadores, con respuestas simuladas de Foundry;
  - firma de webhooks;
  - bloqueo de direcciones privadas al descargar notas.
- **`Radar.ArchitectureTests`** cubre las dependencias entre proyectos, el dominio sin referencias a la infraestructura y
  las convenciones de endpoints, modelo, migraciones y catálogo de fuentes. `LanguageTests` falla si hay español en
  identificadores, comentarios, XML docs, mensajes de log o contratos; los literales que deben coincidir con webs de
  terceros están en `SpanishLiteralsAllowed.txt`, con su razón.
- **La evaluación de `foundry-v1`** contra el despliegue real se omite, salvo que definas `RADAR_FOUNDRY_EVAL=1`.

## Solución de problemas

| Síntoma | Causa probable |
| --- | --- |
| 401 o `NU1301` al restaurar `FvIntegrityAi.Chassis.*` | Falta la fuente `github` del feed de `ey-org` (ver [Requisitos](#requisitos)), o el token venció. |
| La API no conecta con SQL Server (`Login failed for user 'sa'`) | Se regeneró `.env` y la clave nueva no coincide con la del volumen. Recupera el `.env` anterior o empieza de cero con `down -v`. |
| `dev-up.ps1` dice que solo responde Kafka o solo Azurite | Levanta toda la infraestructura de forensic-hub, o detenla y usa `-Standalone`. |
| SUNAT falla con un error del navegador | Instala Microsoft Edge, o usa Chrome con `Radar__Browser__Channel=chrome` en `.env`. |
| Las búsquedas se quedan en `Pending` | El outbox no puede publicar. Revisa que Kafka responda en `localhost:9094`. |
| Las búsquedas se quedan en `Running` | No hay worker para ese perfil. Levanta `Radar.Worker`; a los 15 minutos quedan `Expired`. |
| El puerto 5160 o 5161 está ocupado | Ya hay una API o un worker corriendo. Búscalo con `Get-NetTCPConnection -LocalPort 5160,5161 -State Listen`. |

## Límites conocidos

**Fuentes y clasificación**

- **Bing Noticias por RSS** sirve para probar, pero su licencia no permite uso comercial. Para producción hay que elegir
  un proveedor; las alternativas son Grounding with Bing, GDELT, NewsAPI o Event Registry.
- **`taxonomy-v2`** no distingue homónimos y no detecta víctimas sin pistas claras en el texto. Para eso está
  `foundry-v1`.
- **Las definiciones de `foundry-v1`** están fijas en el código: un cambio en `risk_categories` no le llega.
- **SUNAT** no trae los representantes legales.
- **`summary` y `evidenceQuote` de AM** están en el `payload`; no tienen columnas propias en `findings`.

**Entrega y seguridad**

- **La entrega de mensajes y webhooks** es *at-least-once*, así que los consumidores deben ser idempotentes.
- **La URL del webhook** se valida al registrarla y en cada conexión: solo `https` hacia direcciones públicas.
- **En Development**, si no mandas `X-Radar-Roles`, se conceden todos los roles.

**Operación**

- **Una búsqueda que expira** puede dejar evidencias huérfanas en Blob.
- **Varias instancias de la API:** se admiten. La prueba de integración `MultiInstanceTests` corre dos relays del outbox, dos mantenimientos y dos despachadores de webhooks a la vez, sin doble publicación, doble expiración ni doble entrega ([ADR 0004](docs/adr/0004-servicios-en-segundo-plano-en-la-api.md)). Cada servicio en segundo plano se apaga con su interruptor: `Radar:Outbox:Enabled`, `Radar:Maintenance:Enabled`, `Radar:Webhooks:Enabled`, `Radar:Monitoring:Enabled`, `Radar:Results:ConsumerEnabled` y `Radar:Pipeline:Enabled` (todos `true` por defecto).
- **Todavía no hay** despliegue a stg ni prod: el pipeline llega a QA (ver [Despliegue (QA)](#despliegue-qa)).

## Portal web

El portal vive en `web/` y es Angular 22 (standalone, signals, Vitest, pnpm), con la misma base que `fv-integrity-ai-web`.
Hoy trae cinco pantallas: **Fuentes** (las que usa el cliente elegido), **Nueva búsqueda** (con la casilla para forzar una
consulta nueva), **Búsquedas** (historial paginado), **Detalle** (estado por fuente, hallazgos y descarga de evidencias,
con actualización automática y el botón «Volver a consultar») y **Clientes y fuentes** (administración). Además trae
**Proveedores**: la cartera del cliente elegido con tabla paginada, búsqueda y filtros de estado y hallazgos, carga de Excel
(arrastrar o elegir el .xlsx, resumen y errores por fila, descarga de la plantilla), alta y edición con la lista de países,
archivar y restaurar, «Escanear» seleccionados o todos, y una etiqueta con el último resultado que lleva a la búsqueda.

**Qué fuentes aplican.** Elegir una fuente no garantiza que se consulte: el planificador omite las que no soportan el tipo de persona o el país del sujeto, y las que piden documento sin documento válido. En Fuentes, la columna de ámbito añade «Aplica a» (Persona natural, Persona jurídica o Ambas) y «Requiere documento», con el filtro «Aplica a». En Nueva búsqueda, una vista previa («Se consultarán 27 de 64 fuentes elegidas») lista las que no aplican y su motivo; la regla del portal replica a `SearchPlanner` (no valida el dígito verificador del RUC).

**Mapeo de tipos (solo Administrador).** La página `/mapeo-de-tipos` administra los alias con los que la API traduce el
tipo de sujeto recibido (por ejemplo «Persona Natural») a `Person` o `Company`: lista con filtro, alta, edición y
eliminación con confirmación. Necesita el endpoint `/api/v1/admin/subject-type-aliases` de la API.

**Detalle de una fuente (Fuentes).** La tabla muestra fuente (nombre y código), ámbito (país o «Internacional»),
categoría, caché y última actualización. Al hacer clic en el nombre se abre el panel lateral de la fuente con su
configuración, a quién consulta, qué datos requiere, el enlace «Sitio oficial» (`websiteUrl`) y sus direcciones. El
Administrador edita descripción, caché y tiempo máximo, la habilita o deshabilita y la elimina desde ese panel, siempre con
confirmación. En la sección «Direcciones» se listan las direcciones de la fuente (clave, URL, si es el valor por defecto,
último cambio y quién lo hizo) y su historial paginado. El Administrador además puede editar una URL en la misma
dirección, sin perder de vista las demás (los errores de
validación de la API se muestran en español) y restaurar el valor por defecto con confirmación; el Operador ve lo mismo
sin esos botones. Al guardar o restaurar se envía `If-Match` con la versión de la fuente; si responde 412 el portal
recarga y avisa de que otra persona la cambió. El Cliente no ve direcciones técnicas: su lista de fuentes solo trae el
enlace «Sitio oficial», que se abre en una pestaña nueva. Las fuentes no se crean desde el portal: requieren código y una
migración (ver «Agregar una fuente»).

El menú lateral izquierdo, como en iHub AI, tiene el contexto de trabajo: el **proyecto** (`ihub-ai`, `integrity-plus`,
Spots…, que salen de la base de datos) y, dentro de él, el **cliente** (Aenza, Copeinca…). Todo lo que hagas en el portal
actúa como ese proyecto y ese cliente.

La pantalla **Clientes y fuentes** tiene un árbol **Proyecto → Cliente** y, al elegir un cliente, sus fuentes:

1. **Aplicaciones** (menú Administración): el maestro de aplicaciones que pueden conectarse. **Nuevo cliente:** elige una aplicación del maestro y escribe el nombre del cliente.
2. **Agregar cliente:** elige uno ya registrado o crea uno nuevo (nombre y código). Ese código es el que el proyecto manda en
   `X-Radar-Tenant`.
3. **Fuentes:** marca las que se consultan para ese cliente **en ese proyecto**. Aenza puede usar solo OFAC y SUNAT desde
   iHub AI y otras desde Integrity+. Cuando el proyecto busca por el cliente, Radar aplica esa selección sin que el
   proyecto mande nada más.
4. **Quitar de este proyecto:** desvincula al cliente y borra sus fuentes en ese proyecto.

Con la API y el worker levantados:

```powershell
cd web
pnpm install
pnpm start        # http://localhost:4300, con /api redirigido a http://localhost:5160
```

- **Identidad.** En desarrollo los selectores del menú lateral cambian de proyecto y de cliente (se cargan desde `admin/applications`) y un
  interceptor envía `X-Radar-Application` y `X-Radar-Tenant`. En producción `devAuth` es `null` y ahí se enchufa el token
  de Entra ID.
- **Comandos.** `pnpm build` (producción), `pnpm test --no-watch` y `pnpm exec prettier --check "src/**/*"`.
- **Requisito.** Node 22.22.3, 24.15 o 26 y pnpm 10 (el `packageManager` lo fija en 10.12.4).

### Apariencia, cuenta y atajos

La referencia visual del portal es el prototipo de `docs/design/portal-v2/` (abre `index.html` en el navegador) y el
contexto de producto está en `PRODUCT.md`.

- **Tema.** Sistema (por defecto), claro u oscuro. Los colores salen solo de `web/src/app/styles/_tokens.scss`; el tema
  oscuro redefine los mismos tokens bajo `[data-theme='dark']`. `public/theme-init.js` aplica el tema guardado antes del
  primer pintado (archivo aparte porque la CSP no admite scripts en línea).
- **Menú de cuenta** (pie de la barra lateral): nombre, correo y rol, tema, **Configuración**, atajos, «Ayuda»,
  «Enviar comentarios» (solo si está configurado, ver «Banderas del portal») y «Cerrar sesión». El panel se carga bajo
  demanda para no crecer el bundle inicial.
- **Ayuda** (menú de cuenta): panel lateral modal con tres apartados. «En esta página» muestra la ayuda de la página
  abierta, si la tiene (hoy, la leyenda del resultado de una búsqueda); un acceso a los atajos de teclado; y «Más ayuda»,
  con la guía externa, solo si está configurado `helpUrl`. Escape o «Cerrar» lo cierran y devuelven el foco; se cierra
  también al cambiar de página. Llega en su propio fragmento. Una página aporta su ayuda con
  `<ng-template appHelp="Título">…</ng-template>` (`web/src/app/core/help`): se registra mientras la página vive y el
  panel la muestra con los datos al día de la página.
- **Notificaciones** (campana junto al menú de cuenta, solo con un cliente elegido): es la única entrada a las
  notificaciones desde la barra lateral; ya no hay un enlace «Notificaciones» en el menú. Un punto amarillo indica que
  hay avisos sin leer y el nombre accesible del botón lleva la cantidad; la campana consulta ese número cada 60 s. El
  panel, también cargado bajo demanda, tiene tres pestañas:
  - **Bandeja**: los 8 avisos más recientes del cliente que no están archivados, con la cantidad sin leer en la
    pestaña. Abrir uno lo marca como leído y lleva a su corrida de Monitoreo; el botón ✓ de cada aviso sin leer lo
    marca sin salir del panel, el botón «Archivar» lo pasa al Archivo (y lo marca como leído), y «Marcar todo como
    leído» los marca todos. Lo leído y lo archivado cambian para todo el equipo del cliente (estado compartido,
    ADR 0006).
  - **Correo**: los 8 últimos resúmenes de monitoreo enviados por correo al equipo, con su estado (enviado, pendiente o
    no enviado), destinatario y fecha; el asunto abre la corrida en Monitoreo. Se piden la primera vez que se abre la
    pestaña.
  - **Archivo**: los 8 avisos archivados más recientes, pedidos la primera vez que se abre la pestaña; «Devolver a la
    bandeja» los regresa sin cambiar si estaban leídos.

  Los administradores de EY ven además, en la Bandeja, el selector «Este cliente» / «Todos los clientes». «Todos los
  clientes» muestra los 8 avisos no archivados más recientes de todos los clientes activos
  (`GET /admin/notifications`), cada uno con el sello o logo y el nombre de su cliente, y arriba los clientes con avisos
  sin leer, que filtran la lista. El ✓ marca el aviso como leído para el equipo de su cliente sin cambiar de cliente;
  abrir uno cambia primero a su cliente (si está en alguna de las aplicaciones del administrador; si no, lo avisa) y
  luego lleva a su corrida. En esta vista no hay «Marcar todo como leído». Los operadores y los clientes no ven el
  selector.

  Las pestañas se recorren con las flechas, Inicio y Fin. «Ver todas» abre `/notificaciones` (también se llega desde la
  tarjeta de Inicio). Escape o un clic fuera lo cierran; con la barra contraída se abre a la derecha. La vista de un
  cliente usa los mismos endpoints que la página Notificaciones, que también filtra Bandeja, Sin leer y Archivadas y
  permite archivar o devolver cada aviso.
- **Foto de perfil.** Con SSO, el avatar muestra la foto de la cuenta de Entra (Microsoft Graph `/me/photos/96x96`,
  permiso delegado `User.Read`, pedido en silencio). Si la cuenta no tiene foto, falta el consentimiento o Graph no
  responde, quedan las iniciales; nunca se pide interacción por la foto. La CSP admite `graph.microsoft.com` en
  `connect-src` y `blob:` en `img-src`.
- **Herramientas de desarrollo.** Con `devAuth` (solo `pnpm start`), «Ver como» flota abajo a la derecha, fuera de la
  barra lateral; no existe en los despliegues con SSO. Llega en su propio fragmento, igual que el diálogo de atajos y la
  pantalla «Elegir aplicación y cliente» del administrador, para no crecer el bundle inicial.
- **Configuración** (`/configuracion`): datos de la cuenta (vienen de Entra ID, solo lectura), tema, barra lateral
  contraída y, para el personal de EY, si al entrar se elige contexto cada vez o se abre el último cliente usado. El
  cliente no ve esta última opción: siempre entra a lo suyo.
- **Atajos.** `?` muestra la lista, `Ctrl K` (`⌘ K` en Mac) abre el selector de contexto, `[` contrae o expande la
  barra lateral, `G` luego `I` va a Inicio y `G` luego `B` a Nueva búsqueda. No actúan mientras se escribe ni con un
  diálogo abierto, salvo `Ctrl K`, que funciona también desde un campo de texto.
- **Dónde se guardan.** Todas estas preferencias viven en el `localStorage` del navegador (`radar.theme`,
  `radar.sidebar`, `radar.context.remember`, `radar.context.recent`); no hay API de preferencias por usuario.

### Tarjeta y selector de contexto

- **Tarjeta.** Arriba de la barra lateral, con el cliente elegido y, para el personal de EY, la aplicación. La tapa lleva
  el color de la aplicación y el cliente se ve con su logo; si no tiene, con un sello guilloché que se deriva de su
  código. Con la barra contraída queda solo el logo o el sello. La pantalla inicial del administrador («Elegir aplicación
  y cliente») usa el mismo color y el mismo logo o sello.
- **Color de la aplicación.** Se elige en **Aplicaciones** (al crearla o al editarla) entre seis colores de la paleta, o
  «Automático» para que salga del código. Es el mismo para todos los clientes de esa aplicación.
- **Logo del cliente.** Se sube en **Clientes y fuentes**, en el panel del cliente: PNG, JPEG o WebP de hasta 256 KB, uno
  por cliente sea cual sea la aplicación. Se muestra sobre un fondo blanco en los dos temas, para que los logos pensados
  para fondo claro se lean también en oscuro. El portal lo pide con el token del usuario y lo guarda en memoria mientras
  no cambie su `logoVersion`.
- **Selector (`Ctrl K` o clic en la tarjeta).** Para el personal de EY: aplicaciones a la izquierda, clientes de la
  aplicación a la derecha, búsqueda en ambas columnas (sin distinguir tildes) y los tres últimos contextos usados. Se
  maneja con flechas, `←`/`→` para cambiar de columna, `Enter` para elegir y `Escape` para limpiar la búsqueda o cerrar.
  En móvil las aplicaciones pasan a una fila de chips. Si hay un formulario con cambios sin guardar, pide confirmación
  antes de cambiar de cliente.
- **«+ Agregar».** El administrador lo ve siempre junto a los clientes de la aplicación, tenga o no clientes; lleva a
  Clientes y fuentes con `?agregar=<aplicación>`, que abre «Nuevo cliente» con esa aplicación elegida.
- **Cliente.** Solo ve sus clientes, sin aplicaciones ni «+ Agregar»; con un único cliente la tarjeta es fija.

### Accesibilidad

El portal apunta a WCAG 2.2 AA: primer tab stop «Saltar al contenido», foco al título de cada página y anuncio en una región `aria-live`, diálogos con foco atrapado (Escape cierra y devuelve el foco), menús como disclosure, pestañas con flechas/Inicio/Fin, tablas con nombre accesible y `scope`, y foco visible con contorno sólido (también en modo de alto contraste). `web/src/testing/a11y.spec.ts` corre `axe-core` sobre cada pantalla y rompe el CI ante nuevas violaciones; el contraste de color no se mide en jsdom y se revisa a mano.

### Robustez y UX del portal

- **Errores:** mensaje en español + «Código de soporte» (`traceId`) para pasarlo a soporte; «Reintentar» donde aplica.
- **Acciones sobre un registro:** el detalle y las acciones de una fila se abren en un panel lateral (`ui-dialog` con `drawer`) al hacer clic en su nombre, como en Clientes, Aplicaciones y Fuentes; la tabla solo muestra columnas que caben en una pantalla de 14". El menú emergente `ui-row-actions` no se usa en pantallas nuevas; las que aún lo usan se migrarán en PR posteriores.
- **Confirmaciones:** quitar cliente, desactivar usuario o fuente y cancelar una búsqueda abren un diálogo (`ConfirmService`); el foco empieza en la opción segura. Cambiar de cliente o proyecto con formularios sin guardar pregunta antes (`DirtyGuard`; cada página registra su estado «sucio»).
- **Reintentos seguros:** el envío de una búsqueda reutiliza su `Idempotency-Key` hasta que tiene éxito o cambia la solicitud (la API la conserva 24 h por aplicación + cliente + clave).
- **Consulta del detalle:** cada 3 s mientras está en curso; tras fallos espera el doble (tope 60 s), se detiene con 4xx permanentes y se pausa con la pestaña oculta.
- **Fechas:** `dd/MM/yyyy HH:mm` (`es-PE`, 24 h) con el pipe `fecha`. **Tipografía:** Inter y Azeret Mono (códigos, claves y atajos) autoalojadas (`web/src/app/shared/styles/fonts`, licencia OFL), escala en `rem` con mínimo 0.75rem y cuerpo de 0.875rem.

### Resultado de la búsqueda: leyenda, relevancia y nivel de riesgo

- **Leyenda:** en el panel **Ayuda** («¿Cómo leer estos resultados?», debajo del resumen por severidad), tres tablas, una debajo de otra: «Nivel de riesgo», «Categoría de riesgo» (taxonomía de `GET /risk-categories`) y «Rol en la nota» (acusado, investigado, sentenciado, víctima, mencionado).
- **Relevancia:** columna propia de la tabla de hallazgos, en porcentaje (0–1 → 0–100 %). Es la certeza de que el hallazgo trata del tercero buscado: en medios adversos la estima el clasificador (`relevance`); en listas y registros equivale a la similitud del nombre (0–100) y vale 100 % en los registros de Perú consultados por documento. El texto está en `web/src/app/entities/relevance.ts`.
- **Nivel de riesgo de toda la búsqueda** (primer apartado de la leyenda en **Ayuda** y último apartado del PDF): es la **severidad más alta** entre todos los hallazgos de las fuentes que respondieron (`RiskLevels.From`): Alto, Medio, Bajo o Sin riesgo si no hay hallazgos con severidad; no se suma ni se promedia. La severidad de cada hallazgo la fija su fuente: en listas y registros de Colombia/FBI/sanciones, Alto si coincide el documento o la similitud del nombre es ≥ 95, si no Bajo (Offshore Leaks: Medio/Bajo); en Perú, según la condición del registro; en medios adversos, la mayor de las categorías de la nota, y solo cuentan las notas sobre el tercero (relevancia ≥ `minRelevance`, 60 % por defecto) y adversas. Las fuentes con error, expiradas, canceladas o que no aplican no aportan hallazgos (resultado parcial: el nivel puede estar subestimado). El texto vive en `web/src/app/entities/risk-rule.ts` y en `ReportLabels.RiskRule`; `RiskRuleTextTests` falla si dejan de coincidir.

### Banderas del portal (`config.json`)

nginx genera `/config.json` con variables de entorno del contenedor web. Además de las de Entra ID:

| Variable | Clave en `config.json` | Por defecto | Efecto |
| --- | --- | --- | --- |
| `RADAR_SHOW_EVIDENCE_AND_FOLLOW_UP` | `showEvidenceAndFollowUp` | `false` | Muestra «Evidencia» (descarga) y «Seguimiento» (línea de tiempo por etapa) en el detalle de una búsqueda. Está oculto para la demo; el código sigue ahí. |
| `RADAR_HELP_URL` | `helpUrl` | vacío | Destino de «Más ayuda» en el panel **Ayuda** (se abre en otra pestaña). Solo `https:` o `mailto:`; vacío u otro valor, ese apartado no aparece (el panel sí). |
| `RADAR_FEEDBACK_URL` | `feedbackUrl` | vacío | Destino de «Enviar comentarios» (formulario `https:` o `mailto:`). Mismas reglas que `helpUrl`. |

Para reactivarlo, define `RADAR_SHOW_EVIDENCE_AND_FOLLOW_UP=true` (solo `true` o `false`, sin comillas) y reinicia el contenedor web; en `pnpm start` pon `"showEvidenceAndFollowUp": true` en `web/public/config.json`. El PDF no tiene secciones de evidencia ni seguimiento, así que no cambia. La API y sus endpoints no se tocan.

## Login (Entra ID)

El portal inicia sesión con SSO de Entra ID (MSAL, PKCE) y la API valida el access token con el Bearer de siempre. Los
usuarios viven en `radar.users` (`Admin` administra todo; `Operator` busca y consulta). Se invitan desde **Usuarios**; el
primer ingreso vincula su `oid`. Quien no está en la tabla o está inactivo recibe 403. Los consumidores máquina
(client credentials) no cambian.

1. **App registration SPA** en Entra: redirect URI `https://afv.ey.com/radar/`, exponer la API (scope `access_as_user`,
   `accessTokenAcceptedVersion=2`). El permiso delegado `Microsoft Graph · User.Read` (viene por defecto) habilita la
   foto de perfil; sin él, el avatar muestra iniciales.
2. **API:** `Jwt__Enabled=true`, `Jwt__Authority=https://login.microsoftonline.com/{tenant}/v2.0`,
   `Jwt__Audience=api://{clientId}` y `Radar__Auth__BootstrapAdmins__0=<email>` (primer administrador).
3. **Web:** `RADAR_API_URL`, `RADAR_ENTRA_CLIENT_ID`, `RADAR_ENTRA_TENANT_ID` y `RADAR_ENTRA_API_SCOPE`
   (`api://{clientId}/access_as_user`); nginx los sirve en `/config.json`.

**Sin scope expuesto (modo provisional).** Si el registro todavía no expone `access_as_user`, deja
`RADAR_ENTRA_API_SCOPE` vacío: el portal envía a la API el ID token del usuario (`aud` = client ID, emisor v2.0) y lo
renueva cuando le quedan menos de 5 minutos. En ese modo, `Jwt__Audience` es el client ID (sin `api://`) y el registro
solo necesita la plataforma **SPA** con la redirect URI. La API reconoce a la persona por `scp` o, en el ID token, por su
email/UPN; los tokens de aplicación no traen ninguno de los dos. Cuando el registro exponga el scope, vuelve a la
configuración de los puntos 2 y 3.

**Pantallas.** Sin cuenta, el portal muestra la pantalla de login con el botón «Iniciar sesión con EY SSO»: no redirige
solo y, tras iniciar sesión, vuelve al enlace que el usuario abrió. Si Entra ID devuelve un error (al volver del
redirect, al iniciar sesión o al renovar el token), muestra «No se pudo iniciar sesión» con un mensaje, el código
`AADSTS…`, el identificador de seguimiento (Trace/Correlation ID) cuando existe y el botón «Reintentar»; nunca muestra
tokens ni el fragmento de la URL. Sin acceso (403) sigue la pantalla de acceso denegado, y sin `config.json` válido
«sin configurar». El portal nunca queda en blanco por un fallo de inicio de sesión.

| Código | Causa frecuente | Dónde se corrige |
| --- | --- | --- |
| `AADSTS65005` | El scope de la API no está expuesto o el SPA no tiene el permiso. | App registration: *Expose an API* y *API permissions* (consentimiento). |
| `AADSTS50011` | El redirect URI no coincide con el del registro. | App registration (SPA): redirect URI `https://afv.ey.com/radar/`; revisa también `RADAR_BASE_HREF`. |
| `AADSTS9002326` | El redirect URI está como «Web» y no como «SPA». | App registration: plataforma *Single-page application*. |
| `AADSTS700054` | Falta `response_type` `id_token`/`code` habilitado para el flujo. | App registration: *Authentication*, y que el registro sea SPA. |
| `AADSTS500011` | El recurso (`api://{clientId}`) no existe en el tenant. | Configuración de Radar: `RADAR_ENTRA_API_SCOPE` y `RADAR_ENTRA_CLIENT_ID`; y el Application ID URI del registro. |

Con `config.json` vacío el portal muestra «sin configurar». En desarrollo (`devAuth`) no se usa login. Ningún destino desplegado (QA, stg, prod) usa `Development`: la API falla al arrancar sin `Jwt__*`.

## Autenticación con clave de API

Además del token de Entra ID, una aplicación registrada puede llamar con una **clave de API** que Radar le emite
([ADR 0013](docs/adr/0013-claves-de-api-por-aplicacion.md)). Sirve para sistemas que solo manejan claves, como iHub AI.
Entra ID sigue siendo la forma preferida.

- **Activación:** `Radar__ApiKeys__Enabled=true` (apagado por defecto). Apagado, el esquema no se registra y `X-Api-Key`
  recibe 401. `Jwt__Enabled` sigue siendo obligatorio fuera de Development: las claves complementan a Entra ID.
- **Cabecera:** `X-Api-Key: rdr_{keyId}_{secreto}`, nunca en la URL, siempre por HTTPS. Solo `X-Api-Key` usa la clave; solo
  `Authorization: Bearer` usa Entra ID; las dos juntas, o ninguna, responden 401. En Development, con la opción encendida,
  `X-Api-Key` deja de leer `Radar:Development:ApiKeys`.
- **Emisión:** `POST /admin/applications/{code}/api-keys` (Entra ID, `Tenants.Manage`; ver [Endpoints](#endpoints)). La
  clave se muestra una sola vez; Radar guarda su SHA-256 y la compara en tiempo constante.
- **Qué puede hacer:** los roles de la clave (`Screenings.Create`, `Screenings.Read`, `Sources.Select`), como la
  aplicación de la clave y para los clientes vinculados a ella (`X-Radar-Tenant`). Con clave, las lecturas de búsquedas
  (lista, detalle, resultados, `externalReference`) y la cancelación solo ven las de **su aplicación**. **Denegado por
  defecto:** una clave solo llega a las acciones marcadas con `[ApiKeyAccess]`; en las demás recibe 403
  `API_KEY_NOT_ALLOWED`, y un endpoint nuevo nace cerrado. Abiertas: crear, listar, detalle, resultados y cancelar
  búsquedas; `GET /evidences/{id}/content` (solo evidencias de búsquedas de su aplicación, 404 en otro caso) y
  `PUT /tenant/sources` (la selección ya es por aplicación). Cerradas: dashboard, proveedores, monitoreo,
  `/notifications`, informes, exportaciones, `/me` y `admin/*`. Abrir otra acción exige cambiar la lista conocida de la
  prueba de arquitectura.
- **Fallos:** clave mal formada, desconocida, revocada o vencida responden el mismo 401, sin decir cuál. Se cuentan en la
  métrica `radar.auth.api_key.failures` (etiqueta `reason`: `unknown`, `revoked`, `expired`, `malformed`) y se registran con
  el `key_id`, nunca con la clave. Cada petición con clave lleva `key_id` en el ámbito del log. `last_used_at` se
  actualiza como mucho cada 5 minutos.
- **iHub AI (Servicios externos → Radar):** autenticación «API Key» con la clave emitida; cabecera fija `X-Radar-Tenant`
  con el código del cliente (la aplicación sale de la clave, no hace falta `X-Radar-Application`); ruta del job
  `/api/v1/screenings`, consulta `/api/v1/screenings?externalReference={reference}` y resultados
  `/api/v1/screenings/{id}/results`. El detalle completo está en el ADR.

## Despliegue (QA)

El pipeline usa los workflows reutilizables de
[fv-repository-workflow](https://github.com/ey-org/fv-repository-workflow) con trunk-based development:

- **`ci`** (cada pull request a `main`): `dotnet-verify` sobre `Radar.slnx` (incluye las pruebas de integración, con Testcontainers) y `node-verify` sobre
  `web/` con pnpm. El job `format` ejecuta `dotnet format --verify-no-changes`, y las reglas de estilo de `.editorconfig`
  se aplican en la compilación (`EnforceCodeStyleInBuild`): un warning nuevo rompe el build. También corren `pr-title`
  (conventional commits) y `security`. El worker Python
  (`workers/python`) tiene sus propios jobs: `pytest` con las dependencias bloqueadas y la construcción de su imagen con
  escaneo Trivy (HIGH/CRITICAL con corrección).
- **`security`** (pull requests, push a `main` y lunes semanal): `dependency-review` (SCA) y `secrets` (TruffleHog;
  cualquier hallazgo falla el job). El SAST lo cubre el *default setup* de CodeQL del repositorio (actions,
  javascript-typescript, python); para incluir C# hay que añadirlo a ese setup o pasar a configuración avanzada
  (un workflow de CodeQL no puede coexistir con el default setup).
- **`cd`** (cada merge a `main` o `hotfix/**`): la suite completa, una versión candidata `X.Y.Z-rc.N` con cuatro imágenes
  (`ghcr.io/ey-org/fv-integrity-ai-radar-service/{api,worker,web,python}`) y escaneo con Trivy. En QA se despliegan solo
  `api`, `worker` y `web`: la imagen `python` se publica pero **no se despliega** (INTERPOL sigue desactivada, D-1, y la VM
  no tiene disco para otro contenedor). Desplegarla requiere un cambio aparte en el despliegue.
  Cada imagen se publica con SBOM y provenance (attestations del manifiesto, `docker buildx imagetools inspect
  --format '{{ json .SBOM }}'`).
- **Imágenes base por digest.** Los `FROM` de los Dockerfile (api, worker, web y python) y las imágenes de `compose.yaml` llevan
  `imagen:tag@sha256:…`; Dependabot (`docker` y `docker-compose`) propone el tag y el digest nuevos. No quites el
  digest al actualizar.
- **Parches del sistema operativo.** La etapa final de cada Dockerfile actualiza los paquetes del sistema (`apt-get
  upgrade` o `apk upgrade`) para pasar el escaneo de Trivy. Ese paso monta el índice de seguridad de su distribución
  (Ubuntu `noble-security`, Debian `trixie-security` o Alpine `v3.24/main`), así que la caché de capas lo vuelve a
  ejecutar cuando sale un arreglo. Al cambiar de imagen base a otra versión de la distribución, actualiza esa URL.
- **`deploy`** (manual): vuelve a desplegar una versión de un componente, por ejemplo para un rollback.

En la VM de QA (`USEDPFVPFVVMA02`) cada componente es un contenedor en la red `ihub-qa`, publicado solo en `127.0.0.1`:

| Componente | Contenedor | Puerto en la VM | Salud |
| --- | --- | --- | --- |
| API | `radar-service-api-qa` | 8092 | `/health/ready` |
| Worker | `radar-service-worker-qa` | 8093 | `/health/ready` |
| Web | `radar-service-web-qa` | 8094 | `/` |

El nginx de la VM (lo gestiona `fv-platform-iac`) publica `https://afv.ey.com/radar/` hacia el puerto 8094 quitando el
prefijo. El nginx del portal sirve el front con `<base href>` igual a `RADAR_BASE_HREF` y reenvía `/api/` a
`RADAR_API_URL`, así que la API no necesita ruta pública propia.

**Configuración del repositorio en GitHub.** Variable de repositorio `BASE_VERSION` (por ejemplo `0.1.0`) y Environment
`qa` con:

| Tipo | Nombre | Valor |
| --- | --- | --- |
| Secretos | `AZURE_CLIENT_ID`, `AZURE_TENANT_ID`, `AZURE_SUBSCRIPTION_ID`, `VM_RESOURCE_GROUP`, `VM_NAME` | Los de la identidad federada del repositorio y la VM (los entrega `fv-platform-iac`). |
| Variables | `HOST_PORT_API`, `HOST_PORT_WORKER`, `HOST_PORT_WEB` | `8092`, `8093`, `8094` |
| Variables | `HEALTH_PATH_API`, `HEALTH_PATH_WORKER` | `/health/ready` |
| Variable | `MEMORY_LIMIT_WORKER` | `1536m`: tope de memoria del worker (Chromium) en una VM de 8 GB compartida. |
| Secretos | `APP_ENV_API`, `APP_ENV_WORKER`, `APP_ENV_WEB` | Líneas `CLAVE=valor` de cada contenedor (abajo). |

Cada contenedor recibe solo su `APP_ENV_<COMPONENTE>`. No crees un secreto `APP_ENV` a secas: ningún despliegue lo lee, y el job compartido corre en el environment `qa`, donde un secreto de environment con ese nombre puede tener prioridad sobre el que pasa `cd.yml` y llegar igual a los tres contenedores. Cada secreto se guarda completo: al editarlo, pega todas sus líneas, no solo las nuevas.

`APP_ENV_API` (las claves de [Configuración](#configuración), [Login](#login-entra-id) y, si se envía correo, las `Radar__Email__*` de [Correo](#correo)):

```text
ConnectionStrings__Radar=Server=<sql-mi>;Database=radar;Authentication=Active Directory Managed Identity;User Id=<client-id-mi>;Encrypt=True
Kafka__BootstrapServers=kafka-qa:9092
Radar__Evidences__ServiceUri=https://<cuenta>.blob.core.windows.net/
AZURE_CLIENT_ID=<client-id-mi>
Jwt__Enabled=true
Jwt__Authority=https://login.microsoftonline.com/<tenant>/v2.0
Jwt__Audience=api://<client-id-api>
Radar__Auth__BootstrapAdmins__0=<email>
Radar__Email__Enabled=true
Radar__Email__Provider=SendGrid
Radar__Email__FromAddress=<remitente-verificado>
Radar__Email__SendGridApiKey=<clave-de-sendgrid>
Radar__Email__PortalBaseUrl=<url-publica-del-portal>
```

`APP_ENV_WORKER`: `Kafka__BootstrapServers`, `Radar__Evidences__ServiceUri`, `AZURE_CLIENT_ID` y, si se usa, Foundry.
`APP_ENV_WEB`: `RADAR_API_URL=http://radar-service-api-qa:8080`, `RADAR_BASE_HREF=/radar/` y las `RADAR_ENTRA_*`.

QA nunca corre con `ASPNETCORE_ENVIRONMENT=Development` (SEC-001): ese entorno habilita la autenticación por cabeceras, con la que cualquiera entra como cualquier aplicación. La API se niega a arrancar si `Jwt__Enabled` no es `true` fuera de `Development`. Por eso `APP_ENV_API` lleva siempre las `Jwt__*` y `Radar__Auth__BootstrapAdmins__0` (y no define `ASPNETCORE_ENVIRONMENT=Development`), y `APP_ENV_WEB` lleva `RADAR_API_URL`, `RADAR_BASE_HREF`, `RADAR_ENTRA_CLIENT_ID`, `RADAR_ENTRA_TENANT_ID` y `RADAR_ENTRA_API_SCOPE`. Estos valores llegan solo por los secrets del environment `qa`; no se escriben en el repositorio.

Al arrancar, la API aplica las migraciones; la base `radar` y el usuario de la identidad administrada los crea infraestructura
de antemano. El worker lleva Chromium: si `MEMORY_LIMIT_WORKER` se queda corto, Docker lo reinicia (`OOMKilled` en
`docker inspect`).

### Contenedores en la VM: flags, salud, memoria y logs

El workflow reutilizable `azure-vm-deploy.yml` (fijado a `ce668af`: v2.1.1 con el grupo de runners de EY) arranca cada contenedor con
`docker run -d --restart unless-stopped -p 127.0.0.1:… --env-file … --log-opt max-size=10m --log-opt max-file=3 [--memory $MEMORY_LIMIT]`
(líneas 184-187). Ese es todo el contrato: **no** admite `--shm-size`, `--stop-timeout`, `--cap-drop`, `--read-only` ni
variables que no vengan de `APP_ENV_*`, y **no** añade `--privileged` ni `--cap-add` (SEC-012). Lo que depende de esas
opciones se resuelve en las imágenes (abajo) o queda como pendiente de `fv-repository-workflow`.

| Aspecto | Valor | Dónde |
| --- | --- | --- |
| Reinicio | `unless-stopped` | Reusable, línea 184 |
| Rotación de logs (PERF-006) | `json-file`, 10 MB × 3 archivos por contenedor (≤ 30 MB de log por servicio) | Reusable, línea 186 |
| Limpieza de imágenes | Tras cada despliegue correcto conserva la imagen en uso y la anterior de ese componente (`api`, `worker`, `web`), borra el resto de ese repositorio y después `docker image prune -af --filter "until=720h"` | Reusable, líneas 204-214 |
| `/dev/shm` | 64 MB (por defecto de Docker; el reusable no fija `--shm-size`) | El worker lanza Chromium con `--disable-dev-shm-usage` |
| Tiempo de parada | 10 s (por defecto de Docker; el reusable no fija `--stop-timeout`) | Pendiente, ver el PR de WP-09 |
| Capabilities | Las de Docker por defecto; sin `--privileged` ni `--cap-add` | Reusable |

**Salud.** Cada imagen declara `HEALTHCHECK` (intervalo 30 s, timeout 5 s, 3 reintentos, 60 s de arranque; 10 s en la web).
La API y el worker no tienen `curl` ni `wget` y no se instalan paquetes para esto: `bash` abre el socket (`/dev/tcp`) y pide
`/health/live` (vivo, no «listo»: una caída de la base de datos no marca la API como `unhealthy`). La web usa el `wget` de
busybox contra `/`. Docker solo **informa** (`docker inspect --format '{{.State.Health.Status}}'`); el despliegue no lo usa:
el reusable sondea desde el host `http://127.0.0.1:$HOST_PORT$HEALTH_PATH` con `curl` (`HEALTH_PATH_API` y
`HEALTH_PATH_WORKER` = `/health/ready`, la web `/`) y, si falla, vuelve a la imagen anterior. Por eso el `HEALTHCHECK` no
cambia cuándo QA considera sano un despliegue.

**Memoria del worker (PERF-002).** Dentro de `MEMORY_LIMIT_WORKER=1536m` conviven el heap .NET, la memoria nativa y Chromium.
Por defecto .NET limita su heap al 75 % del cgroup (~1,1 GB), casi todo el límite. La imagen del worker fija:

| Ajuste | Valor | Motivo |
| --- | --- | --- |
| `DOTNET_gcServer` | `0` (Workstation GC) | Un solo heap pequeño; el GC de servidor reserva heaps por núcleo en una VM compartida. |
| `DOTNET_GCHeapHardLimitPercent` | `40` (~614 MB con 1536m) | El heap .NET no pasa del 40 % del límite del contenedor; el resto queda para Chromium y memoria nativa. Si el límite del contenedor cambia, el tope se ajusta solo. |
| `Radar__Browser__Args__0` | `--disable-dev-shm-usage` | Con 64 MB de `/dev/shm`, Chromium puede caerse en páginas pesadas; con el flag usa `/tmp`. |

Son variables de entorno de la imagen (no secretos); `APP_ENV_WORKER` puede sobrescribirlas sin reconstruir. La API no
lleva ajustes de memoria: hoy no tiene `MEMORY_LIMIT_API`.

**Sandbox de Chromium (SEC-012).** Playwright lanza Chromium con `--no-sandbox` y así se queda: con el perfil seccomp por
defecto de Docker, sin capabilities y como usuario no root, Chromium aborta con `No usable sandbox!` (comprobado con la
imagen). Activarlo exigiría `--cap-add=SYS_ADMIN` o un perfil seccomp propio, y el reusable no admite ninguna de las dos
cosas. Riesgo aceptado: solo `SunatScraper` usa el navegador (medios adversos descarga con `SafeWebFetcher`, sin
Chromium); el proceso corre como usuario sin privilegios, sin capabilities añadidas, sin `--privileged`, y el worker no
accede a la base de datos. Se comprobó que el worker funciona con `--cap-drop ALL --security-opt no-new-privileges`
(Chromium, SUNAT y healthcheck), por lo que esas opciones son seguras de adoptar en el reusable.

**Límites de memoria por contenedor de Radar (PERF-008).**

| Contenedor | Límite hoy en QA | Medido (local) | Límite propuesto |
| --- | --- | --- | --- |
| `radar-service-worker-qa` | `1536m` (`MEMORY_LIMIT_WORKER`) | Pico de cgroup 375–387 MiB (ver abajo) | Se mantiene `1536m` |
| `radar-service-api-qa` | Sin límite | ~115 MiB en reposo | **[Pendiente]** |
| `radar-service-web-qa` | Sin límite | ~14 MiB en reposo | **[Pendiente]** |

El % de holgura que debe quedar libre en la VM (8 GB, sin swap, compartida con otros servicios y con Kafka) es una decisión
abierta: **[Pendiente]**. No se puede cerrar PERF-008 sin los límites de los demás contenedores de la VM (fuera de este
repositorio) ni esa cifra.

**Pico de memoria del worker y D-11 (ARCH-009).** Método: imagen del worker construida del repositorio, ejecutada con
`--memory 1536m` junto a Kafka y Azurite de `compose.yaml`, API en `Development`; seis búsquedas simultáneas de
`ALICORP S.A.A.` (RUC válido, `refresh: true`) con `demo-a` (OFAC, ONU, SUNAT, AM y las fuentes del RUC), y lectura de
`/sys/fs/cgroup/memory.peak` del contenedor:

| Escenario | Pico (cgroup) |
| --- | --- |
| Worker en reposo (Http + Browser, sin Chromium abierto) | ~55 MiB |
| 1 búsqueda con Chromium (SUNAT) | ~304 MiB |
| 6 búsquedas simultáneas, `GCHeapHardLimitPercent=40` | 375 MiB |
| 6 búsquedas simultáneas, límite por defecto (75 %) | 387 MiB |

Sin `OOMKilled` en ninguna corrida. **Alcance de la medición:** desde una red corporativa con inspección TLS OFAC no fue
alcanzable (la lista SDN, la más grande, no se cargó), AM no tiene Foundry configurado y no se verificó el contenido de
SUNAT. Es una cota inferior, no el soak test B3 (PERF-002 sigue pidiendo ese soak en QA). Con ~390 MiB frente a 1536 MiB
no hay evidencia de que Http y Browser tengan que separarse por memoria; **la decisión D-11 sigue abierta** y no se toma
en este cambio. La imagen ya permite separarlos sin código (dos instancias con distinto `Radar:Worker:Profiles`).

## Registro de decisiones (ADR)

- [ADR 0001](docs/adr/0001-tenant-cliente-aplicaciones-canales.md): el cliente es el tenant y las aplicaciones son canales.
- [ADR 0002](docs/adr/0002-kit-ui-propio-sobre-cdk.md): kit de UI propio sobre CDK.
- [ADR 0003](docs/adr/0003-limite-global-por-fuente.md): límite global por fuente.
- [ADR 0004](docs/adr/0004-servicios-en-segundo-plano-en-la-api.md): servicios en segundo plano y varias instancias.
- [ADR 0005](docs/adr/0005-politica-de-configureawait.md): política de ConfigureAwait.
- [ADR 0006](docs/adr/0006-monitoreo-y-notificaciones.md): monitoreo periódico y notificaciones.
- [ADR 0007](docs/adr/0007-roles-cliente-y-correo.md): rol `Client` vinculado a sus clientes, inicio del cliente y canal de correo.
- [ADR 0008](docs/adr/0008-inventario-terceros-correo-y-reporte-pdf.md): inventario de terceros, correo con adjunto y reporte PDF (PDFsharp-MigraDoc, no QuestPDF).

## Segunda etapa

- **PJ (CEJ) con el worker Python.** El CEJ tiene protección anti-bot (Radware) y captcha, y pide identificar a quien
  consulta. Antes de implementarlo hace falta una decisión legal o de negocio.
- **Pruebas de integración con Testcontainers:** SQL real, aislamiento por cliente, outbox y webhooks.
- **Despliegue a stg y prod.** `docker-release` de fv-repository-workflow todavía libera una sola imagen por repositorio.

## Entrega asíncrona: plazos, mensajes apartados y alertas

- **Plazo.** Cada solicitud a un worker lleva `expiresAt` (`requestedAt` + `SearchTimeoutMinutes`). El worker, C# o
  Python, no ejecuta una solicitud vencida y responde `Failed` con `EXPIRED`; la búsqueda queda `Expired`.
- **Plazo desde el despacho** (`Radar:Maintenance:DeadlineFromDispatch`, apagado por defecto; ADR 0011, paso 1). Con la
  opción activa, el tiempo de espera en el outbox y el de ejecución se cuentan por separado:
  - Mientras espera en el outbox (por ejemplo, detrás del límite de concurrencia de su fuente), la búsqueda tiene
    `QueueTimeoutMinutes` desde su creación (60 por defecto).
  - Al publicarla, el relay reescribe `expiresAt` con la hora de publicación + `SearchTimeoutMinutes`. Mantenimiento
    expira las `Running` por `startedAt`.
  - El relay no publica una solicitud cuyo `expiresAt` ya pasó: la quita del outbox y marca la búsqueda `Expired`
    en la misma transacción.
  - El `expiresAt` de la traza (`GET /screenings/{id}`) muestra el plazo que aplica en cada etapa.
- **Prioridad en el outbox** (`Radar:Outbox:DispatchPolicy`, `Fifo` por defecto; ADR 0011, paso 2). Cada búsqueda entra
  al outbox con una clase: **interactiva** (una evaluación individual, `POST /api/v1/screenings`) o **masiva** (lotes de
  proveedores y corridas de monitoreo). Con `Fifo` el relay publica por orden de llegada, sin mirar la clase. Con
  `Priority`:
  - Las interactivas salen primero, aunque lleguen detrás de miles de masivas.
  - Las masivas conservan una parte de cada lote mientras esperan (`Radar:Outbox:BulkShare`, `0.2` por defecto; al
    menos 1 mensaje), así una corrida de monitoreo nunca se detiene. La parte que no usan la toman las interactivas.
  - Dentro de cada clase, la más antigua primero. El límite de concurrencia de cada fuente se aplica igual.
  - Los mensajes que no son búsquedas y los que ya estaban en el outbox antes del cambio cuentan como interactivos.
- **Reparto justo por cliente** (`Radar:Outbox:DispatchPolicy = PriorityFair`; ADR 0011, paso 3). Igual que `Priority`,
  y además, dentro de cada clase, los clientes se turnan: primero la búsqueda más antigua de cada cliente, luego la
  segunda de cada uno, y así. Una corrida de monitoreo grande de un cliente ya no retiene las búsquedas de otro. Los
  mensajes sin cliente (los que no son búsquedas y los anteriores al cambio) toman su turno como un cliente más.
- **Mamparo para fuentes lentas** (`Radar:Outbox:SlowSources:Enabled`, apagado por defecto; ADR 0011, paso 5). AM y
  GOBPE usan el clasificador y tardan decenas de segundos; en el tópico `http` bloquean la cabeza de su partición y las
  fuentes rápidas esperan detrás. Con la opción activa, la API publica sus búsquedas en `radar.search.requested.slow`, con
  consumidores propios, en lugar de `radar.search.requested.http`. El catálogo no cambia (siguen con perfil `Http`): la
  ruta se decide por configuración y se apaga sin desplegar.
  - **Qué fuentes.** `Radar:Outbox:SlowSources:Sources` (por defecto `AM` y `GOBPE`; vacío usa esos dos). Solo se
    desvían fuentes con perfil `Http`.
  - **Worker.** Lee `Slow` por defecto (`Radar:Worker:Profiles` = `Http`, `Browser`, `Slow`) con 2 bucles
    (`Radar:Worker:Consumers:Slow`); `Http` sigue con 3 y `Browser` con 1. Los bucles nunca superan las particiones del
    tópico. Regla de escala: particiones ≥ réplicas × bucles del perfil más cargado.
  - **Tópico.** La API y el worker lo crean al arrancar con `Radar:Outbox:TopicPartitions` y `Radar:Worker:Partitions`
    particiones (3); un tópico existente conserva las suyas.
  - **Activación.** Primero se despliega el worker que lee `Slow`; después se agrega `Radar__Outbox__SlowSources__Enabled=true`
    a `APP_ENV_API` y se vuelve a desplegar la API. Para apagarla, se quita la línea y se despliega la API; los mensajes
    que ya estaban en el tópico `slow` los termina el worker.
- **Orden.** Solo se garantiza el orden por clave de partición (la búsqueda). Entre búsquedas no hay orden y no se
  necesita: un mensaje que falla ya no bloquea a los demás.
- **Mensajes apartados.** Si Kafka rechaza un mensaje del outbox `Outbox:MaxAttempts` veces (10) mientras el resto se
  publica, el relay lo aparta (`parked_at`) y sigue. Se ve en `GET /admin/outbox` y se devuelve a la cola con
  `POST /admin/outbox/{id}/replay`. Una caída total de Kafka no aparta nada.
- **Cancelación.** Una búsqueda cancelada queda `Failed` con `ErrorCode = Cancelled`; el evento sí la distingue
  (`screening.cancelled`, `summary.cancelled`).
- **Alertas.** El meter `ForensicHub.Radar.Delivery` expone `radar.outbox.parked` y `radar.webhooks.failed`; alerta con
  cualquier valor mayor que 0 en 15 minutos.
- **Observabilidad del pipeline.** El meter `ForensicHub.Radar.Pipeline` expone la antigüedad del outbox
  (`radar.outbox.oldest_age`, `radar.outbox.pending`, `radar.outbox.parked.current`), las búsquedas en vuelo y su
  antigüedad (`radar.searches.in_flight`, `radar.searches.oldest_in_flight_age`) y el contador de búsquedas expiradas
  (`radar.searches.expired`). Se muestrean cada `Radar:Pipeline:SampleIntervalSeconds` (30; `Radar:Pipeline:Enabled`).
  El worker Python propaga el `traceparent` y, con `RADAR_PYTHON_HEALTH_PORT`, sirve `/health/live`, `/health/ready` y
  `/metrics`. Umbrales de alerta, panel y diagnóstico: [`docs/observability.md`](docs/observability.md).
- **Limitación.** El envío a Kafka sigue ocurriendo dentro de la transacción de base de datos (acotado por
  `PublishTimeoutSeconds`); moverlo fuera queda como mejora.
