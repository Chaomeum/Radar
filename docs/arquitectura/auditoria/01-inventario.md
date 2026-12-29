# 01 — Inventario

Fase 1 de la auditoría. Foto del sistema en `origin/main` `2ab0970`. Cada afirmación lleva evidencia (`ruta:línea` o
comando y resultado) y se marca **[Hecho]** (verificado) o **[Inferencia]** (deducido). Lo que no se pudo verificar dice
"No verificado" y tiene su pregunta en [09-preguntas-abiertas.md](09-preguntas-abiertas.md).

## 1. Árbol del repositorio (3 niveles, sin dependencias ni artefactos)

```text
.
├── .github/            workflows (ci, cd, deploy, security, pr-title), instrucciones y skills de agentes, plantilla de PR
├── contracts/          messages/*.schema.json (JSON Schema de los mensajes Kafka, generados desde Radar.Contracts)
├── docs/
│   ├── adr/            ADR 0001–0008 y 0010–0015 (no hay 0009; el índice del README solo lista 0001–0008)
│   ├── arquitectura/   README (C4 L1/L2), busqueda, seguridad-e-integraciones, extensibilidad-e-ia
│   ├── audit/          auditoría técnica previa (en inglés) y backlog WP-00…WP-32
│   └── design/ …       maquetas, cobertura de fuentes, observabilidad, glosario
├── scripts/            radar.ps1 (pila local) y utilitarios
├── src/
│   ├── Radar.Api/          host ASP.NET Core: REST, EF Core, migraciones, outbox, webhooks, monitoreo, correo
│   ├── Radar.Contracts/    DTO y mensajes públicos
│   ├── Radar.Execution/    ejecución de búsquedas compartida por los workers .NET
│   ├── Radar.Sources/      64 scrapers, navegador Playwright, matching, clasificadores de riesgo
│   └── Radar.Worker/       host consumidor de Kafka
├── tests/
│   ├── Radar.ArchitectureTests/  reglas de arquitectura como pruebas
│   ├── Radar.IntegrationTests/   WebApplicationFactory + Testcontainers
│   └── Radar.UnitTests/
├── web/                portal Angular (src/app/{pages,widgets,shared,core})
└── workers/python/     worker Python (radar_worker/, tests/)
```

## 2. Desplegables

| Desplegable | Lenguaje / runtime | Punto de entrada | Imagen | Se despliega en QA |
| --- | --- | --- | --- | --- |
| API | C# / .NET 10 (ASP.NET Core) | `src/Radar.Api/Program.cs:18-27` | `src/Radar.Api/Dockerfile` (sdk/aspnet 10.0) | Sí (`.github/workflows/cd.yml:91-96`) **[Hecho]** |
| Worker .NET | C# / .NET 10 + Playwright Chromium + Xvfb | `src/Radar.Worker/Program.cs:18-32` | `src/Radar.Worker/Dockerfile:25,46-48` (arranca Xvfb `:99` y luego `dotnet`) | Sí **[Hecho]** |
| Worker Python | Python ≥ 3.12 | `python -m radar_worker` (`workers/python/radar_worker/__main__.py`) | `workers/python/Dockerfile` (python:3.12-slim-trixie) | **No**: se publica pero no se despliega (`cd.yml:3-4,78-81`) **[Hecho]** |
| Portal web | TypeScript / Angular 22 | `web/src/main.ts` | `web/Dockerfile` (nginx-unprivileged) | Sí **[Hecho]** |

Bibliotecas (no desplegables): `Radar.Contracts` (sin dependencias), `Radar.Sources`, `Radar.Execution`.
Grafo de proyectos: Api→Contracts; Sources→Contracts; Execution→Sources; Worker→Execution; sin ciclos y vigilado por
`tests/Radar.ArchitectureTests/.../ProjectDependencyTests.cs:10-30` **[Hecho]**. Solo la API toca la base de datos y solo
`Radar.Sources` toca el navegador (`InfrastructureTests.cs:9-62`) **[Hecho]**.

Tamaño (comando `git ls-files <glob>` + conteo de líneas) **[Hecho]**:

| Área | Archivos | Líneas |
| --- | --- | --- |
| C# `src/` | 554 | 29 740 |
| C# `tests/` | 181 | 14 176 |
| TypeScript `web/src` | 196 | 21 931 |
| HTML + SCSS `web/src` | 44 | 6 771 |
| Python `workers/python` | 20 | 1 616 |
| SQL migraciones | 53 | 2 085 |

## 3. Dependencias principales

| Ecosistema | Dependencia | Versión | Evidencia | Observación |
| --- | --- | --- | --- | --- |
| NuGet (interno) | `FvIntegrityAi.Chassis.*` (Hosting, Messaging.Kafka, OpenApi, Persistence.EFCore, Persistence.Migrations) | 0.1.1 | `Directory.Packages.props:5-10` | Feed `ey-org` de GitHub Packages; versión 0.x **[Hecho]** |
| NuGet | Microsoft.EntityFrameworkCore.SqlServer | 10.0.15 | `Directory.Packages.props` | **[Hecho]** |
| NuGet | Confluent.Kafka | 2.16.0 | ídem | **[Hecho]** |
| NuGet | Microsoft.Playwright | 1.65.1 | ídem | Chromium en el worker **[Hecho]** |
| NuGet | Azure.Identity / Azure.Storage.Blobs | 1.21.0 / 12.30.2 | ídem | **[Hecho]** |
| NuGet | AngleSharp, PDFsharp-MigraDoc, DocumentFormat.OpenXml | 1.11.0 / 6.2.4 / 3.5.1 | ídem | HTML, PDF, Excel **[Hecho]** |
| NuGet | OpenTelemetry 1.20.x, DotNetEnv 3.2.0 | — | ídem | **[Hecho]** |
| NuGet (pruebas) | xUnit 2.9.3, Testcontainers.MsSql 4.17.0, ArchUnitNET 0.13.5, coverlet | — | ídem | **[Hecho]** |
| npm | Angular 22.2.x, @azure/msal-angular/browser 5.31.0, RxJS 7.8.2, TypeScript 6.0.3, Vitest 5.1.1, axe-core 4.14.1 | — | `web/package.json` | **[Hecho]** |
| pip | confluent-kafka, azure-storage-blob, curl_cffi | fijadas con hash | `workers/python/pyproject.toml`, `requirements*.txt` | **[Hecho]** |
| pip (extra) | `captcha = ["ddddocr>=1.5"]` | — | `workers/python/pyproject.toml:17` | Declarada; ningún `import ddddocr` en el código **[Hecho]** |

Dependencias abandonadas o sin mantenimiento: ninguna identificada. Estado upstream de cada paquete: **No verificado**
(no se consultaron registros externos).

## 4. Almacenes de datos

| Almacén | Uso | Evidencia |
| --- | --- | --- |
| SQL Server, esquema `radar` | Datos transaccionales; 53 migraciones embebidas; tablas núcleo `tenants`, `applications`, `application_tenants`, `sources`, `tenant_sources`, `risk_categories`, `risk_terms`, `subjects`, `screening_requests`, `screening_subjects`, `source_searches`, `source_results`, `findings`, `evidences`, `webhook_deliveries`, `outbox_messages`; luego `users`, `suppliers`, monitoreo, notificaciones, `source_search_calls`, `subject_type_aliases` | `src/Radar.Api/Resources/Db/Migration/V20261201000000__initial_schema.sql:7-302`; `RadarDbContext.cs` (526 líneas, 35 `DbSet`) **[Hecho]** |
| Azure Blob Storage | Evidencias (HTML/PDF/capturas) por `tenant/yyyy/MM/resultId` | `src/Radar.Execution/Evidences/BlobEvidenceStore.cs:11-46`, `src/Radar.Execution/Evidences/EvidencePaths.cs:9-15`, `workers/python/radar_worker/evidence.py`; lectura en API `src/Radar.Api/Infrastructure/Evidences/BlobEvidenceReader.cs` **[Hecho]** |
| Caché | En memoria por proceso (catálogos, alias); reutilización de resultados por cliente en SQL (ADR 0012) | `docs/adr/0012-*.md` **[Hecho]**; no hay Redis **[Hecho]** (sin dependencia) |

## 5. Comunicación entre componentes

```mermaid
flowchart LR
  web[Portal Angular] -- HTTPS REST + MSAL --> api[API .NET]
  ext[Aplicaciones cliente] -- HTTPS REST + API key / JWT --> api
  api -- outbox → Kafka radar.search.requested.{http,browser,slow,python} --> wk[Worker .NET]
  api -. radar.search.requested.python .-> py[Worker Python<br/>no desplegado]
  wk -- radar.search.completed / failed --> api
  py -. completed / failed .-> api
  wk -- evidencias --> blob[(Azure Blob)]
  api -- lectura evidencias --> blob
  api --- sql[(SQL Server)]
  api -- webhook HMAC --> cli[Endpoint del cliente]
```

Tópicos: `src/Radar.Contracts/Topics.cs:6-22` **[Hecho]**. Esquemas: `contracts/messages/*.schema.json`, sincronizados con
Python por `tests/.../MessageSchemaContractTests.cs` y `workers/python/tests/test_message_schemas.py` **[Hecho]**.
Configuración Kafka .NET desde `KafkaOptions` del chassis (`OutboxRelay.cs:25,84`; `KafkaSearchResultPublisher.cs:13`); no
hay `SecurityProtocol`/`Sasl` en el repositorio (`git grep -i -E "SecurityProtocol|Sasl"` sin resultados) y el productor
Python solo fija `bootstrap.servers` (`workers/python/radar_worker/kafka_io.py:43`) **[Hecho]**. Cifrado y autenticación del
broker en QA: **No verificado**.

## 6. Integraciones externas

| Integración | Dirección | Evidencia |
| --- | --- | --- |
| 64 fuentes públicas (listas de sanciones, registros, gacetas, contratación) | Salida, HTTP o Chromium | `src/Radar.Sources/ServiceCollectionExtensions.cs:65-158` **[Hecho]** |
| Google News RSS y Bing News (medios adversos) | Salida; envía el nombre del sujeto | `AdverseMediaScraper.cs:73-84,221-255` **[Hecho]** |
| Azure AI Foundry (clasificador opcional) | Salida; apagado por defecto | `FoundryRiskClassifier.cs:172-209,247-254`; backlog D-8 abierta (`docs/audit/backlog.md:37`) **[Hecho]** |
| Microsoft Entra ID (MSAL, JWT) y claves de API por aplicación | Entrada | `web/src/app/core/auth/auth.service.ts`, `Jwt:Enabled`, `docs/adr/0013-claves-de-api-por-aplicacion.md` **[Hecho]** |
| Webhooks a clientes | Salida, HMAC, protección SSRF | `WebhookDispatcher.cs:145-180`, `WebhookOptions.cs:34-43` **[Hecho]** |
| Correo (notificaciones, reporte adjunto) | Salida | `src/Radar.Api/Email/*`, ADR 0007/0008 **[Hecho]** |
| Power BI | Tableros embebidos propuestos en `docs/adr/0010-tableros-power-bi.md:3` (estado «Propuesta»); maquetas estáticas en `web/public/maquetas/power-bi/` | **[Hecho]**; integración real en QA: **No verificado** |

## 7. Configuración y secretos

- Configuración por `appsettings*.json` + variables de entorno; en QA, secretos de entorno de GitHub `APP_ENV_API`,
  `APP_ENV_WORKER`, `APP_ENV_WEB` (`.github/workflows/cd.yml:102-120`) **[Hecho]**. Azure Key Vault: no se usa (sin
  referencia en el código) **[Hecho]**.
- **Credenciales de terceros versionadas** en una migración aplicada: `src/Radar.Api/Resources/Db/Migration/V20261203000200__peru_more_sources.sql:11,14`
  (usuario, contraseña y secreto de cliente de un servicio de INDECOPI dentro del JSON `settings`). Las líneas 17 y 20 de
  la misma migración contienen usuario/contraseña de SEACE que parecen valores públicos de ejemplo **[Inferencia]**. El
  backlog lo registra como WP-02 / SEC-004, bloqueado hasta la rotación (`docs/audit/backlog.md:69`) **[Hecho]**. No se
  reproducen valores aquí.
- Identificadores internos versionados: GUID de aplicaciones en `V20261201000100__seed_catalog.sql:420,431,438`; endpoint
  literal de Foundry en `README.md:982,997` **[Hecho]**.
- Claves de desarrollo conocidas de Azurite en `workers/python/radar_worker/settings.py:8-13` y
  `src/Radar.Api/appsettings.Development.json:16-20` (valores públicos de emulador, riesgo bajo) **[Hecho]**.

## 8. CI/CD

| Workflow | Disparador | Qué hace | Evidencia |
| --- | --- | --- | --- |
| `ci.yml` | PR a `main` | `dotnet-verify` reutilizable (build + test de `Radar.slnx`), web (pnpm + Vitest), pytest, Trivy de la imagen Python, `dotnet format` | `.github/workflows/ci.yml:17-105` **[Hecho]** |
| `cd.yml` | push a `main` y `hotfix/**` (ignora `docs/**`, `**.md`) | verify, publica 4 imágenes con Trivy bloqueante, despliega api/worker/web en la VM de QA | `cd.yml:6-12,64-120` **[Hecho]** |
| `deploy.yml` | manual | redeploy a QA | **[Hecho]** |
| `security.yml` | PR + semanal | dependency review, TruffleHog | **[Hecho]** |
| `pr-title.yml` | PR | conventional commits | **[Hecho]** |

No hay destino stg ni prod (`README.md:1523`; `cd.yml:4`) **[Hecho]**. El `dotnet-verify` externo **sí** ejecuta las
pruebas de integración con Testcontainers: en el job «verify / Build and test» de la PR #212 (`gh run view 50126504101
--job 154562154824 --log`) pasan `Radar.ArchitectureTests` (440), `Radar.UnitTests` (814 + 1 omitida) y
`Radar.IntegrationTests` (276) **[Hecho]**.

## 9. Pruebas

| Suite | Volumen | Evidencia |
| --- | --- | --- |
| .NET unitarias + arquitectura + integración | 723 `[Fact]`/`[Theory]` en 144 archivos | `git grep -c -E "\[(Fact|Theory)"` **[Hecho]** |
| Integración | WebApplicationFactory + SQL real con Testcontainers | `tests/Radar.IntegrationTests/Infrastructure/RadarFixture.cs` **[Hecho]** |
| Web | 63 `*.spec.ts` (Vitest), axe-core | **[Hecho]** |
| Python | 5 archivos, 39 pruebas | **[Hecho]** |
| Evaluación IA | `FoundryEvalTests` solo con `RADAR_FOUNDRY_EVAL=1` (manual) | `tests/Radar.UnitTests/.../FoundryEvalTests.cs:18-55` **[Hecho]** |
| Humo contra fuentes reales | No existe suite programada | **[Hecho]** (sin workflow ni prueba que llame a sitios reales) |

Umbral de cobertura: no configurado (coverlet referenciado sin umbral) **[Hecho]**.

## 10. Observabilidad

Serilog + OpenTelemetry vía chassis; medidores `ForensicHub.Radar.Pipeline/Delivery/Messaging/ApiKeys/Reuse`
(`src/Radar.Api/Infrastructure/Messaging/PipelineMetrics.cs:13-27`); `traceparent` viaja en Kafka; el worker Python no
emite spans (`docs/observability.md`) **[Hecho]**. `PipelineMonitor` vigila búsquedas atascadas **[Hecho]**.

## 11. Prompts y configuración de IA

| Elemento | Evidencia |
| --- | --- |
| Prompt `foundry-v1` embebido, declara que el artículo es dato y no instrucción | `src/Radar.Sources/Classification/Prompts/foundry-v1.txt:1-5` **[Hecho]** |
| Separación `instructions` / `input`, `store=false`, salida `json_schema` estricta | `FoundryRiskClassifier.cs:215-254` **[Hecho]** |
| Validación y caída a la taxonomía determinista `taxonomy-v2` | `FoundryRiskClassifier.cs:282-322,549-552` **[Hecho]** |
| Conjunto de evaluación | `tests/Radar.UnitTests/Fixtures/foundry-v1-cases.json` **[Hecho]** |
| Instrucciones para agentes de código | `.github/copilot-instructions.md`, `.github/instructions/*.md`, `.github/skills/*` **[Hecho]**; no hay `AGENTS.md` ni `CLAUDE.md` **[Hecho]** |
