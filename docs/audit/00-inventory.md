# 00 — Repository inventory (coordinator, phases 1–2)

- **Repository:** `ey-org/fv-integrity-ai-radar-service`, branch `main`, HEAD `20705f1` ("ci: deploy the QA components one at a time (#21)").
- **Preflight:** `git fetch origin` then `git rev-list --left-right --count HEAD...origin/main` → `0 0` (aligned).
- **Size:** 364 tracked files. Read-only inventory; nothing was built, run or installed.
- **Purpose:** shared discovery for the six specialists. Do not repeat it; drill down from here. Items under "Leads" are **unverified** pointers, not findings.

## 1. Solution and projects

| Project | Kind | Depends on | Evidence |
| --- | --- | --- | --- |
| `src/Radar.Api` | ASP.NET Core Web (REST, EF Core, DbUp migrations, outbox, result consumer, maintenance, webhooks) | `Radar.Contracts` | `src/Radar.Api/Radar.Api.csproj:1-37` |
| `src/Radar.Worker` | ASP.NET Core Web host (health probes only) for the C# worker | `Radar.Execution` | `src/Radar.Worker/Radar.Worker.csproj:1-17`, `src/Radar.Worker/Program.cs:20-22` |
| `src/Radar.Execution` | Library: Kafka consumer, executor, evidence store, result publisher | `Radar.Sources` | `src/Radar.Execution/Radar.Execution.csproj:1-27` |
| `src/Radar.Sources` | Library: `ISourceScraper` implementations, Playwright, matching, risk classifiers | `Radar.Contracts` | `src/Radar.Sources/Radar.Sources.csproj:1-30` |
| `src/Radar.Contracts` | Library: Kafka messages, topics, shared types | none | `src/Radar.Contracts/Radar.Contracts.csproj:1-8` |
| `tests/Radar.UnitTests` | xUnit | Api, Contracts, Execution, Sources | `tests/Radar.UnitTests/Radar.UnitTests.csproj:27-32` |
| `tests/Radar.ArchitectureTests` | xUnit + ArchUnitNET | all `src` projects | `tests/Radar.ArchitectureTests/Radar.ArchitectureTests.csproj:28-34` |
| `workers/python` | Python ≥ 3.12 worker (`radar_worker`) | Kafka, Blob only | `workers/python/pyproject.toml:5-14` |
| `web` | Angular 22 SPA (`RadarWeb`) | REST `/api/v1` | `web/package.json:1-39`, `web/angular.json:15-97` |

Solution file: `Radar.slnx:1-13` (the Python worker and `web/` are outside it).

## 2. Frameworks, versions and dependencies

**.NET** — SDK `10.0.100` with `rollForward: latestMajor` (`global.json:2-5`); `net10.0`, nullable, `TreatWarningsAsErrors`, XML docs (`Directory.Build.props:3-8`). Central package management with transitive pinning (`Directory.Packages.props:3-4`).

| Group | Packages (version) | Evidence |
| --- | --- | --- |
| Internal chassis | `FvIntegrityAi.Chassis.{Hosting, Messaging.Kafka, OpenApi, Persistence.EntityFrameworkCore, Persistence.Migrations}` `0.1.1` (GitHub Packages, `ey-org`) | `Directory.Packages.props:5-14`, `nuget.config:6-16` |
| Third party | AngleSharp 1.11.0, Asp.Versioning.* 10.2.x, Azure.Identity 1.21.0, Azure.Storage.Blobs 12.30.1, Confluent.Kafka 2.16.0, DotNetEnv 3.2.0, EF Core SqlServer 10.0.14, Microsoft.Playwright 1.65.1 | `Directory.Packages.props:16-27` |
| Tests | xunit 2.9.3, ArchUnitNET 0.13.5, coverlet 6.0.4, Mvc.Testing 10.0.11, Testcontainers.MsSql 4.16.0, JsonSchema.Net 9.7.0 (the last three are declared but not referenced by any test project) | `Directory.Packages.props:29-39`, `tests/Radar.UnitTests/Radar.UnitTests.csproj:12-17` |
| Transitive pins | JwtBearer, OpenApi, Caching.Hybrid, OpenTelemetry 1.20.x, Swashbuckle.SwaggerUI 10.3.1, Cryptography.Pkcs | `Directory.Packages.props:41-53` |

**Python** — `confluent-kafka>=2.5`, `azure-storage-blob>=12.22`, `curl_cffi>=0.7`; optional `ddddocr` (captcha), `pytest` (`workers/python/pyproject.toml:10-18`). Lower bounds only; no lock file.

**Web** — Angular 22.2.x, `@angular/cdk` 22.2.6, `@azure/msal-browser` ^5.31.0, rxjs 7.8, TypeScript ~6.0.3, Vitest ^4.1.12, jsdom, Prettier; pnpm 10.12.4, Node `^22.22.3 || ^24.15.0 || >=26` (`web/package.json:13-38`). Lock file `web/pnpm-lock.yaml`. No component library. Budgets: initial 650/700 kB (`web/angular.json:45-56`).

## 3. Entry points and runtime components

| Component | Entry point | Hosted services / main loop | Evidence |
| --- | --- | --- | --- |
| API | `src/Radar.Api/Program.cs:17-25` (migrates DB on start, line 22) | `MaintenanceService`, `WebhookDispatcher`, `ApiTopicsInitializer`, `OutboxRelay`, `SearchResultsConsumer` | `src/Radar.Api/RadarApiConfiguration.cs:183-202` |
| C# worker | `src/Radar.Worker/Program.cs:18-32` | `WorkerTopicsInitializer`, `SearchRequestConsumer` | `src/Radar.Execution/ServiceCollectionExtensions.cs:34-38` |
| Python worker | `workers/python/radar_worker/main.py:16` | `run_consumer` threads | `workers/python/radar_worker/kafka_io.py:54` |
| Portal | `web/src/main.ts`, routes `web/src/app/app.routes.ts:3-50` | nginx (`web/nginx.conf.template:10-24`) proxies `/api/` and serves `/config.json` | `web/Dockerfile:10-25` |

API wiring: chassis without OpenApi/Permissions/Caching (`RadarApiConfiguration.cs:56-60`); auth = Entra Bearer when `Jwt:Enabled`, else a Development handler, else startup failure (`RadarApiConfiguration.cs:88-107`); URL-segment versioning (`:109-127`); CORS empty by default (`:129-147`); SQL Server with retry (`:149-157`); non-Kafka broker refused outside Development (`:195-211`).

## 4. REST endpoints (`/api/v{version}`, all `ApiVersion(1.0)`)

| Route | Verbs | Policy | Evidence |
| --- | --- | --- | --- |
| `screenings` | POST, GET; `{id}` GET; `{id}/cancel` POST; `{id}/results` GET | create / read screenings | `src/Radar.Api/Screening/ScreeningsController.cs:13-113` |
| `sources`, `risk-categories` | GET | `ReadCatalog` | `src/Radar.Api/Catalog/SourcesController.cs:11-41` |
| `tenant`; `tenant/sources` | GET; PUT | `ReadCatalog`; `SelectSources` | `src/Radar.Api/Tenancy/TenantController.cs:11-43` |
| `evidences/{id}/content` | GET | `ReadScreenings` | `src/Radar.Api/Results/EvidencesController.cs:16-28` |
| `me`; `me/projects` | GET | `ReadCatalog` | `src/Radar.Api/Admin/MeController.cs:12-39` |
| `admin/applications` | GET, GET `{code}`, POST, PATCH `{code}`, PUT `{code}/tenants`, PUT `{code}/tenants/{tenant}/sources` | `ManageTenants` | `src/Radar.Api/Admin/AdminApplicationsController.cs:13-108` |
| `admin/tenants` | GET, GET `{code}`, POST, PATCH `{code}` | `ManageTenants` | `src/Radar.Api/Admin/AdminTenantsController.cs:13-69` |
| `admin/sources` | GET, PATCH `{code}`, DELETE `{code}` | `ManageSources` | `src/Radar.Api/Admin/AdminSourcesController.cs:10-48` |
| `admin/users` | GET, POST, PATCH `{id}` | `ManageTenants` | `src/Radar.Api/Admin/AdminUsersController.cs:10-45` |
| `admin/executions` | GET | `ManageTenants` | `src/Radar.Api/Admin/AdminExecutionsController.cs:12-25` |

Roles (app roles): `Screenings.Create`, `Screenings.Read`, `Sources.Select`, `Sources.Manage`, `Tenants.Manage` (`src/Radar.Api/Infrastructure/Security/RadarRoles.cs:6-23`); policies (`:37-61`). Portal roles `Admin` (all) / `Operator` (create, read, select) (`src/Radar.Api/Infrastructure/Security/PortalRoles.cs:4-18`). Headers `X-Radar-Application`, `X-Radar-Tenant`, `X-Radar-Roles` (Development only) (`README.md:226-247`). Health: `/health/live`, `/health/ready` via chassis; DB readiness check (`RadarApiConfiguration.cs:155-156`).

## 5. Messaging contracts (Kafka)

- Topics: `radar.search.requested.{http|browser|python}`, `radar.search.completed`, `radar.search.failed`; key = search id (`src/Radar.Contracts/Topics.cs:3-22`).
- Headers `event-type` (`radar.search.*.v1`) and `event-id` (`src/Radar.Contracts/EventTypes.cs:7-15`).
- Profiles `Http`, `Browser`, `Python` (`src/Radar.Contracts/ExecutionProfile.cs:4-14`); DB check constraint (`src/Radar.Api/Resources/Db/Migration/V20261201000000__initial_schema.sql:66`).
- Python mirrors the contract by hand (`workers/python/radar_worker/contracts.py:23-190`); no shared schema (`README.md:823`).
- Webhooks: `screening.completed`, HMAC signer (`src/Radar.Api/Notifications/WebhookSigner.cs`), dispatcher without redirects (`RadarApiConfiguration.cs:186-192`).

## 6. Persistence

- One SQL Server database `radar`, schema `radar` (`RadarApiConfiguration.cs:32-36`); 16 DbUp scripts embedded (`src/Radar.Api/Radar.Api.csproj:24-26`, `src/Radar.Api/Resources/Db/Migration/`).
- Tables: tenants, applications, application_tenants, tenant_sources, sources, risk_categories, risk_terms, subjects, screening_requests, screening_subjects, source_searches, source_results, findings, evidences, outbox_messages, webhook_deliveries, users (`README.md:122-137`, `V20261202000000__users.sql`).
- Tenant global query filters: `src/Radar.Api/Infrastructure/Persistence/RadarDbContext.cs:183-258` (8 entities).
- Seed data in migrations: catalog plus demo tenants/applications (`V20261201000100__seed_catalog.sql:414-438`; `README.md:137,238`).
- Source catalog: **40 rows** (37 `Http`, 1 `Browser` = SUNAT, 2 `Python` = PJ and INTERPOL); PJ deactivated (`V20261203000000__deactivate_pj.sql:2`); INTERPOL is `Python` (`V20261201000700__interpol_source.sql:10`). C# registration: `src/Radar.Sources/ServiceCollectionExtensions.cs:65-123`; Python registry: `workers/python/radar_worker/registry.py:25-29`.
- Evidences: Azure Blob (`src/Radar.Execution/Evidences/BlobEvidenceStore.cs`, `src/Radar.Api/Infrastructure/Evidences/BlobEvidenceReader.cs`).

## 7. Configuration (keys only; never reproduce values)

- API: `Jwt`, `Database:MigrateOnStartup`, `Messaging:Broker`, `Kafka`, `Pagination`, `Radar:{Cors,Evidences,Outbox,Maintenance,Webhooks}`; `SearchTimeoutMinutes = 15` (`src/Radar.Api/appsettings.json:22-68`).
- Worker: `Radar:Worker` (profiles, consumers Http=3/Browser=1, `MaxAttempts`, `MaxProcessingSeconds = 270`), `Radar:Browser`, `Radar:Classification:Foundry` (`src/Radar.Worker/appsettings.json:23-49`).
- Python: env vars (`workers/python/radar_worker/settings.py:28-42`); falls back to the public Azurite development key (`settings.py:8-12`).
- Local: `.env.example` (keys `RADAR_DB_PASSWORD`, `RADAR_DB_PORT`, `ConnectionStrings__Radar`); `compose.yaml:8-71` (SQL Server 2022 `latest`, standalone Kafka 3.9.0, Azurite 3.35.0); scripts `scripts/dev-up.ps1`, `scripts/radar.ps1`.
- QA env is injected as `APP_ENV_{API,WORKER,WEB}` secrets (`.github/workflows/cd.yml:81-88`, `README.md:782-809`).

## 8. Containers, CI/CD and supply chain

| Item | Evidence |
| --- | --- |
| API image: SDK 10.0 build → aspnet 10.0, `apt-get upgrade`, `USER $APP_UID`, port 8080 | `src/Radar.Api/Dockerfile:3-19` |
| Worker image: aspnet 10.0 + Playwright Chromium `--with-deps`, `USER $APP_UID` | `src/Radar.Worker/Dockerfile:10-23` |
| Web image: node 22-alpine build → `nginx-unprivileged:1.31-alpine`, `apk upgrade`, user 101 | `web/Dockerfile:2-25` |
| Python image: `python:3.12-slim`, non-root uid 10001, no OS upgrade, not released | `workers/python/Dockerfile:2-10` |
| `ci` (PR): reusable `dotnet-verify` with `test-filter: Category!=Integration`, `node-verify` | `.github/workflows/ci.yml:17-34` |
| `cd` (main/hotfix): verify, publish api/worker/web RC to GHCR with Trivy (`scan-blocking`), deploy QA sequentially | `.github/workflows/cd.yml:19-88` |
| `deploy` (manual, QA only) | `.github/workflows/deploy.yml:1-40` |
| `pr-title` (conventional commits), `security` (dependency review) | `.github/workflows/pr-title.yml`, `.github/workflows/security.yml:14-20` |
| Reusable workflows pinned by SHA (`fv-repository-workflow` v2.1.0) | `.github/workflows/ci.yml:19` |
| Dependabot: nuget, npm, docker (api, worker, web), actions, docker-compose | `.github/dependabot.yml:1-67` |
| CODEOWNERS: contributors for `*`, admins for `/.github/` | `.github/CODEOWNERS:4-7` |

QA topology: three containers on `ihub-qa`, ports 8092–8094 bound to 127.0.0.1, worker memory limit variable `MEMORY_LIMIT_WORKER` (`README.md:768-792`).

## 9. Tests

| Suite | Count | Evidence |
| --- | --- | --- |
| `Radar.UnitTests` | 114 `[Fact]/[Theory]` in 21 files (classification, tenancy, screening, sanctions parsers, webhook signer, SSRF policy) | `tests/Radar.UnitTests/**` |
| `Radar.ArchitectureTests` | 33 rules: project dependencies, infrastructure boundaries, endpoints (versioned, policy, no anonymous, tenant scoping), migrations, file layout, XML docs, source catalog ↔ scrapers | `tests/Radar.ArchitectureTests/Architecture/*.cs` |
| Web (Vitest) | 24 `it()` in 6 specs | `web/src/**/*.spec.ts` |
| Python (pytest) | 7 tests | `workers/python/tests/test_worker.py` |
| Integration | none in repo (no `Radar.IntegrationTests` project, no `Trait("Category", …)`) | `Radar.slnx:9-12` |
| Foundry live eval | opt-in via `RADAR_FOUNDRY_EVAL=1` | `README.md:672` |

## 10. Documentation and conventions (phase 2)

- Docs: `README.md` (825 lines, Spanish; `README.md:1-825`), `CHANGELOG.md` (105 lines, `[Unreleased]` only, `CHANGELOG.md:8`), one ADR (`docs/adr/0001-tenant-cliente-aplicaciones-canales.md`), `docs/radar-anterior-vs-nuevo.md`, `docs/Radar-presentacion-corta.pptx`.
- **Agent instructions:** none (`AGENTS.md`, `.github/copilot-instructions.md`, `CLAUDE.md`, `.github/instructions/` absent).
- **Automated rules:** ArchitectureTests (section 9); `.editorconfig:21-48` (file-scoped namespaces, `_camelCase` private fields, `I` prefix) as warnings, which `TreatWarningsAsErrors` turns into build errors; Prettier for web (`web/.prettierrc`). No Python linter/formatter config.
- **Documented extension pattern:** new source = `ISourceScraper` + registration in `AddRadarSources` + `V{yyyyMMddHHmmss}__*.sql` row, no per-source tables (`README.md:629-650`; `tests/Radar.ArchitectureTests/Architecture/MigrationScriptsTests.cs:57`).
- **Known limits declared by the repo:** webhook URL not validated against private IPs; Development grants all roles without `X-Radar-Roles`; outbox relay and maintenance assume one API instance; no stg/prod (`README.md:686-708`). QA runs `ASPNETCORE_ENVIRONMENT=Development` until Entra exists (`README.md:811-813`).
- **Language mix:** Spanish README/Dockerfile/csproj descriptions and portal routes (`web/src/app/app.routes.ts:4-47`: `buscar`, `busquedas`, `fuentes`…), English C# identifiers and XML docs.

## 11. Leads for specialists (unverified — confirm or discard)

1. Python worker is not built or deployed (`.github/workflows/cd.yml:40-49`), yet INTERPOL is an active `Python` source (`V20261201000700__interpol_source.sql:10`). → ARCH, PERF, API
2. `InternalsVisibleTo Radar.IntegrationTests` (`src/Radar.Api/Radar.Api.csproj:34`) with no such project; CI filter `Category!=Integration` matches nothing (`.github/workflows/ci.yml:22`). → CODE, SEC
3. Dependabot has no `pip` ecosystem and no `/workers/python` Docker directory (`.github/dependabot.yml:3-67`); Python deps are unpinned (`workers/python/pyproject.toml:10-14`). → SEC, CODE
4. `global.json` `rollForward: latestMajor` (`global.json:4`) and `mssql/server:2022-latest` (`compose.yaml:10`) are non-reproducible. → SEC, PERF
5. An Office lock file is committed: `docs/~$Radar-presentacion-corta.pptx`. → CODE
6. Demo tenants/applications are seeded by migrations that also run in QA (`V20261201000100__seed_catalog.sql:414-438`, `src/Radar.Api/Program.cs:22`). → SEC, ARCH
7. `README.md:713` says the portal has five screens; routes define eight (`web/src/app/app.routes.ts:6-47`). → UX
8. Worker image installs Chromium with `--with-deps` and the worker hosts Http+Browser in one process (`src/Radar.Worker/Dockerfile:18-20`, `src/Radar.Worker/appsettings.json:25-29`). → PERF, ARCH

## 12. Not inventoried

Scraper internals (`src/Radar.Sources/**`), Angular component internals, the chassis package source code (external, `ey-org`), the reusable workflows in `ey-org/fv-repository-workflow`, `fv-platform-iac`, runtime state of the QA VM, and the `.pptx`.
