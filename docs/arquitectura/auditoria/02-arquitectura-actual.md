# 02 — Arquitectura actual

Fase 2. Describe lo que **existe** en `main` `2ab0970`, no lo que se planea. Complementa (no reemplaza) los diagramas de
[docs/arquitectura/README.md](../README.md) y el detalle de [busqueda.md](../busqueda.md).

## 1. C4 nivel 1 — contexto

```mermaid
flowchart TB
  analista["Operador / analista EY<br/>(portal)"]
  admin["Administrador EY<br/>(portal)"]
  cliente["Usuario del cliente<br/>(rol Client, portal)"]
  app["Aplicación cliente<br/>(p. ej. iHub AI, API REST)"]
  radar(["Integrity Radar"])
  fuentes["~64 fuentes públicas<br/>sanciones, registros, gacetas, contratación"]
  medios["Google News RSS / Bing News"]
  foundry["Azure AI Foundry<br/>(opcional, apagado)"]
  entra["Microsoft Entra ID"]
  correo["Servidor de correo"]
  webhook["Endpoint webhook del cliente"]

  analista --> radar
  admin --> radar
  cliente --> radar
  app --> radar
  radar --> fuentes
  radar --> medios
  radar -. si se habilita .-> foundry
  radar --> entra
  radar --> correo
  radar --> webhook
```

## 2. C4 nivel 2 — contenedores tal como se despliegan hoy

```mermaid
flowchart LR
  subgraph QA["VM de QA (Azure)"]
    web["Portal web<br/>Angular + nginx"]
    api["API<br/>ASP.NET Core .NET 10<br/>REST, outbox, 9 servicios en segundo plano"]
    wk["Worker .NET<br/>Kafka + HTTP + Chromium/Xvfb"]
  end
  py["Worker Python<br/>(imagen publicada, NO desplegada)"]
  kafka[["Kafka"]]
  sql[("SQL Server<br/>esquema radar")]
  blob[("Azure Blob<br/>evidencias")]

  web -->|REST /api/v1| api
  api --> sql
  api -->|outbox → requested.{http,browser,slow}| kafka
  kafka --> wk
  wk -->|completed / failed| kafka
  kafka --> api
  wk --> blob
  api -->|lee| blob
  kafka -. requested.python .-> py
```

Evidencia **[Hecho]**: despliegue `cd.yml:91-96` (solo api, worker, web); Python fuera (`cd.yml:3-4,78-81`); INTERPOL,
su única fuente, desactivada (`src/Radar.Api/Resources/Db/Migration/V20261205000100__deactivate_interpol.sql:1-3`);
servicios en segundo plano de la API (`src/Radar.Api/RadarApiConfiguration.cs:231-299`): `SubjectTypeAliasRefresher`,
`MaintenanceService`, `MonitoringScheduler`, `PipelineMonitor`, `WebhookDispatcher`, `EmailDispatcher`,
`ApiTopicsInitializer`, `OutboxRelay`, `SearchResultsConsumer` (ADR 0004 los mantiene en la API con interruptores).

## 3. Flujo de datos personales y fronteras de confianza

```mermaid
flowchart LR
  subgraph Cliente["Frontera 1: cliente / usuario"]
    u["Entrada: nombre, tipo, país,<br/>documento (RUC/NIT/DNI), tipo de documento"]
  end
  subgraph Radar["Frontera 2: Radar (Azure, EY)"]
    api["API"]
    sql[("SQL: radar.subjects<br/>nombre, nombre normalizado,<br/>tax_id, subject_key")]
    outbox[("SQL: outbox_messages<br/>payload con sujeto")]
    kafka[["Kafka: SubjectDescriptor<br/>tipo, nombre, país, taxId"]]
    wk["Worker"]
    blob[("Blob: evidencias<br/>tenant/yyyy/MM/resultId")]
    logs[("Logs / trazas<br/>(RUC y texto de artículos)")]
  end
  subgraph Terceros["Frontera 3: terceros fuera del control de EY"]
    src["Fuentes públicas<br/>(nombre y/o documento)"]
    news["Google / Bing<br/>(nombre)"]
    ai["Azure AI Foundry<br/>(nombre, tipo, país, taxId,<br/>titulares y fragmentos)"]
    hook["Webhook del cliente<br/>(id y estado)"]
  end
  u --> api --> sql
  api --> outbox --> kafka --> wk
  wk --> src
  wk --> news
  wk -. apagado por defecto .-> ai
  wk --> blob
  wk --> logs
  api --> logs
  api --> hook
```

| Dato | Dónde entra | Dónde queda | A qué tercero sale | Evidencia |
| --- | --- | --- | --- | --- |
| Nombre, tipo, país, documento | `POST /api/v1/screenings` | `radar.subjects`, `outbox_messages.payload`, mensaje Kafka | Fuentes, Google/Bing (nombre), Foundry (si se activa) | `src/Radar.Api/Screening/ScreeningSubjectInput.cs:6-30`; `src/Radar.Contracts/SubjectDescriptor.cs:4-12`; `AdverseMediaScraper.cs:73-84,221-255`; `FoundryRiskClassifier.cs:172-209` **[Hecho]** |
| Fecha de nacimiento | No se recibe | — | — | `ScreeningSubjectInput.cs:6-30` **[Hecho]** |
| `subject_key` | Calculado (SHA-256 de tipo, país, documento y nombre normalizado, por cliente) | `radar.subjects` | — | `ScreeningInput.cs:30-31` **[Hecho]**. Es seudónimo, no anónimo: con los datos de entrada se recalcula **[Inferencia]** |
| Respuesta de la fuente | Worker | `source_results.payload` (JSON), `findings`, evidencias en Blob | — | `SearchResultsIngestor.cs:25-164`; `BlobEvidenceStore.cs:11-46` **[Hecho]** |
| Documento (RUC) en logs | Worker | Logs estructurados | Destino de logs (No verificado) | `src/Radar.Sources/Peru/SunatScraper.cs:165,253-254`; mensajes de error con RUC `OsceScraper.cs:29-31`, `SunatScraper.cs:65-67` que `SearchExecutor` registra **[Hecho]** |
| Texto de artículos en logs | Worker | Logs | ídem | `FoundryRiskClassifier.cs:347-418,551,605-609` **[Hecho]** |
| Llamadas a fuentes | Worker | `source_search_calls` (30 días) con redacción de correos, secuencias de ≥ 6 dígitos y URL solo host; no redacta nombres | — | `src/Radar.Contracts/SourceCallRedactor.cs:6-29`; `MaintenanceService.cs:73-209` **[Hecho]** |

Retención **[Hecho]** (`src/Radar.Api/Screening/MaintenanceService.cs:73-209`): llamadas a fuentes 30 días, outbox 7 días,
claves de idempotencia 24 h. **No hay purga** de `subjects`, `screening_*`, `source_results`, `findings` ni evidencias, ni
supresión por titular del dato. Quién consultó: `requested_at`/`requested_by` (`ScreeningService.cs:111`); **no hay campo
de finalidad** **[Hecho]**.

Región de Foundry y del destino de logs: **No verificado**.

## 4. Traza extremo a extremo de una búsqueda

| # | Paso | Archivo:línea |
| --- | --- | --- |
| 1 | `POST /api/v1/screenings` (política `RadarPolicies`, `[TenantScoped]`) | `src/Radar.Api/Screening/ScreeningsController.cs:17,43,55-60` |
| 2 | Validación y normalización; cálculo de `SubjectKey` | `src/Radar.Api/Screening/ScreeningInput.cs:30-31,37-99` |
| 3 | Plan: fuentes del cliente aplicables al tipo de sujeto y país | `src/Radar.Api/Screening/SearchPlanner.cs:11-69` |
| 4 | Una transacción: `screening_requests`, `source_searches`, `outbox_messages` | `src/Radar.Api/Screening/ScreeningService.cs:67-174,325-345` |
| 5 | Outbox → Kafka `radar.search.requested.{perfil}` | `src/Radar.Api/Infrastructure/Messaging/OutboxRelay.cs:96-116,122-228,396-408` |
| 6 | Consumo en el worker, descarte de vencidos | `src/Radar.Execution/Messaging/SearchRequestConsumer.cs:54-73` |
| 7 | Ejecución: timeout, reintentos lineales con jitter, `Retry-After`, semáforo por fuente | `src/Radar.Execution/SearchExecutor.cs:25-193` |
| 8 | Evidencia a Blob y nuevo `MessageId` del resultado | `SearchExecutor.cs:158-177,172,194` |
| 9 | Publicación `radar.search.completed`/`failed` | `src/Radar.Execution/Messaging/KafkaSearchResultPublisher.cs:17-45` |
| 10 | Consumo en la API | `src/Radar.Api/Infrastructure/Messaging/SearchResultsConsumer.cs:48-100` |
| 11 | Ingesta idempotente (ignora búsquedas ya terminadas) y hallazgos | `src/Radar.Api/Results/SearchResultsIngestor.cs:14,25-164,196-198` |
| 12 | Cierre del screening y nivel de riesgo | `src/Radar.Api/Screening/ScreeningCompletion.cs:17-108` |
| 13 | Webhook firmado | `src/Radar.Api/Notifications/WebhookDispatcher.cs:145-180` |
| 14 | Lectura: `GET /screenings/{id}/results`, `/report.pdf` | `ScreeningsController.cs:135-157`; `src/Radar.Api/Reports/ScreeningReportService.cs` |

Variantes que reutilizan el mismo pipeline **[Hecho]**: lote de proveedores (`src/Radar.Api/Suppliers/SuppliersController.cs:176-190,234-246`
→ `SupplierScreeningService` con prioridad `Bulk`) y monitoreo (`src/Radar.Api/Monitoring/MonitoringScheduler.cs:131-175`
→ `MonitoringRunStarter.cs:368-395`, origen `Automatic`).

## 5. Modelo de dominio implícito

```mermaid
classDiagram
  Tenant "1" --> "*" Application : canales
  Tenant "1" --> "*" Subject
  Tenant "1" --> "*" ScreeningRequest
  ScreeningRequest "1" --> "*" ScreeningSubject
  ScreeningSubject "*" --> "1" Subject
  ScreeningRequest "1" --> "*" SourceSearch
  SourceSearch "*" --> "1" Source
  SourceSearch "1" --> "0..1" SourceResult
  SourceResult "1" --> "*" Finding
  SourceResult "1" --> "*" Evidence
  Tenant "1" --> "*" Supplier
  Supplier --> Subject
```

- No existen las entidades **Caso**, **revisión/disposición del analista**, **beneficiario final**, **relación societaria** ni
  grafo de entidades **[Hecho]** (`git grep -i -E "class (Case|Disposition|Ownership|Relationship)\b"` sin resultados en `src/`).
  `docs/dominio/malla-societaria.md` no existe **[Hecho]**.
- Las entidades son anémicas (`src/Radar.Api/Infrastructure/Persistence/Subject.cs:6-35`) y las reglas viven en servicios y
  clases `*Rules` **[Hecho]**.
- El detalle propio de cada fuente va en `source_results.payload` JSON con `payload_schema_version`; los hallazgos se
  normalizan en `findings` (categoría, severidad, `classifier_version`, URL, fecha) — `src/Radar.Contracts/FindingMessage.cs:4-39` **[Hecho]**.
- El aislamiento por cliente se aplica con filtros globales de EF (`RadarDbContext.cs:273-393`); los catálogos (`sources`,
  `risk_categories`, `risk_terms`) son compartidos **[Hecho]**. No existe una "base compartida" de resultados entre clientes;
  la reutilización es por cliente (ADR 0012) **[Hecho]**.

## 6. Lo que esta arquitectura hace bien

- Outbox transaccional + consumidor idempotente: no se pierden ni duplican búsquedas (pasos 4, 5 y 11).
- Separación API / worker por perfil de ejecución: el contenido no confiable de la web (Chromium) queda fuera del proceso
  que tiene la base de datos (`InfrastructureTests.cs:9-62`).
- Contratos versionados (`SchemaVersion`, JSON Schema compartido con Python).
- Reglas de arquitectura ejecutables (ArchUnitNET) que impiden la erosión.
