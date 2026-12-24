# Integrity Radar — Consolidated Technical Audit

- **Repository:** `ey-org/fv-integrity-ai-radar-service`, branch `main`, HEAD `20705f1` (aligned with `origin/main`, `0 0`).
- **Method:** read-only audit by six specialists (ARCH, CODE, API, UX, SEC, PERF), coordinated and consolidated by the Lead Software Architect. Nothing was built, run, scanned, load-tested or deployed; no external service or VM was contacted.
- **Sources:** `00-inventory.md` and the six specialist reports in this folder (see Annex). Every finding below links back to its specialist report, which holds the full Finding-format fields.
- **Conventions:** *[Pendiente]* = value to be defined by the business, never invented here. *[Estimate]* = unmeasured. No secret or VM configuration value is reproduced in this document.

---

## 1. Executive summary

Integrity Radar is a well-structured **modular monolith** (ASP.NET Core API + Kafka-driven workers + Angular portal) with good foundations: a transactional outbox, idempotent result ingestion, tenant global query filters enforced by architecture tests (33 ArchUnit rules in CI), HMAC-signed webhooks, an SSRF policy for source calls, a clean `ISourceScraper` extension pattern, SHA-pinned CI with a blocking Trivy release gate and Dependabot. **The architecture does not need to be replaced**; the recommended target keeps its shape (see §7).

The risks concentrate on **how it is deployed and proved**, not on how it is designed:

1. **QA runs Development authentication (Critical, SEC-001).** By the repository's own documentation, anyone who reaches the QA API is authenticated as an all-roles user and can choose the application/roles via headers. This breaks Security AC1 and chains into the webhook SSRF (SEC-002) and admin-controlled source settings (SEC-003). It is the only P0 security item.
2. **An active source has no deployed consumer (High, ARCH-001).** INTERPOL is an active `Python`-profile source, but CD publishes only api/worker/web. Every screening that includes it waits for the 15-minute expiry and ends `CompletedWithErrors`.
3. **The critical paths are unproven.** No integration tests exist (the CI filter would exclude them anyway), the core orchestration classes have no unit tests, there is no committed OpenAPI contract and the C#, Python and TypeScript contracts are hand-mirrored and have drifted (CODE-002, CODE-003, API-012, API-013). Tenant isolation against real SQL Server (Security AC2) cannot be demonstrated.
4. **Specific exposures:** webhook SSRF (SEC-002), `/me/projects` lists all applications and tenants to any role (API-011), worker memory/Chromium risk inside one 1536m cgroup on a no-swap VM (PERF-002), evidence not downloadable from the portal (UX-001) and inaccessible dialogs (UX-002).
5. **Agent-first maintainability is not yet enabled:** no agent instructions (CODE-018), one ADR, mixed Spanish/English contract text (API-007), vocabulary drift (CODE-006), and a Python worker outside CI/CD and supply-chain governance (SEC-010).

**Findings:** 128 raw findings from six reports; **107 after de-duplication** (21 duplicates merged into a primary ID).

| Severity | Raw (as reported) | Consolidated |
| --- | --- | --- |
| Critical | 1 | **1** |
| High | 13 | **9** |
| Medium | 64 | **55** |
| Low | 50 | **42** |
| **Total** | **128** | **107** |

**Quality attributes (29 acceptance criteria, §5):** Met 5 · Partial 13 · Not met 6 · *[Pendiente]* 5 (business values missing). Security is the weakest attribute (no criterion fully met); Maintainability has the strongest automation (architecture tests) but lacks agent instructions.

**Top recommendation:** fix the deployment posture first (P0: SEC-001 plus an explicit INTERPOL decision), then build the safety net (Testcontainers integration tests in CI with no category exclusion, a committed OpenAPI contract with a breaking-change diff, contract tests C#↔Python), and only then refactor or extend.

---

## 2. Technology and dependency inventory

Full inventory with evidence: `00-inventory.md` §1–9; security view of dependencies: `SEC-report.md` §6. Versions carry **no vulnerability claim** (no scanner was run).

| Layer | Technology (version) | Evidence |
| --- | --- | --- |
| Runtime | .NET SDK 10.0.100, `rollForward: latestMajor`; `net10.0`, nullable, `TreatWarningsAsErrors` | `global.json:2-5`, `Directory.Build.props:3-8` |
| API | ASP.NET Core, Asp.Versioning 10.2.x, EF Core SqlServer 10.0.14, DbUp migrations at startup | `Directory.Packages.props:16-27`, `src/Radar.Api/Program.cs:22` |
| Internal chassis | `FvIntegrityAi.Chassis.*` 0.1.1 (hosting, Kafka, OpenAPI, persistence, migrations; GitHub Packages) — **not inspected** | `Directory.Packages.props:5-14`, `nuget.config:6-16` |
| Messaging | Confluent.Kafka 2.16.0; topics `radar.search.requested.{http,browser,python}`, `radar.search.completed/failed` | `src/Radar.Contracts/Topics.cs:3-22` |
| Scraping | AngleSharp 1.11.0, Microsoft.Playwright 1.65.1 (Chromium), 40 catalog sources (37 Http, 1 Browser, 2 Python) | `00-inventory.md` §6 |
| Storage | SQL Server (schema `radar`, 16 DbUp scripts), Azure Blob for evidences (Azurite locally) | `src/Radar.Api/Radar.Api.csproj:24-26` |
| AI | Optional Azure AI Foundry risk classifier (Entra auth, strict output schema) | `src/Radar.Worker/appsettings.json:23-49` |
| Python worker | Python ≥ 3.12, confluent-kafka, azure-storage-blob, curl_cffi; `>=` bounds, no lock file; not built or deployed by CD | `workers/python/pyproject.toml:5-18` |
| Portal | Angular 22 (lock resolves 22.3.0 per UX), `@angular/cdk`, `@azure/msal-browser` ^5.31, Vitest, pnpm 10.12.4; no component library; nginx-unprivileged | `web/package.json:13-38`, `web/Dockerfile:2-25` |
| Tests | xUnit 2.9.3 (114 unit tests), ArchUnitNET (33 rules), Vitest (7 spec files), pytest (7 tests, not in CI); Testcontainers.MsSql, Mvc.Testing, JsonSchema.Net **declared but unreferenced** | `Directory.Packages.props:29-39` |
| CI/CD | Reusable workflows pinned by SHA (`fv-repository-workflow` v2.1.0), Trivy blocking on release, dependency review, Dependabot (nuget, npm, docker, actions, compose; **no pip**), conventional-commit PR titles, CODEOWNERS | `.github/workflows/*.yml`, `.github/dependabot.yml:1-67` |
| QA runtime | Three containers (api, worker, web) on a shared 8 GB VM with a shared Kafka broker; only the worker has a documented memory limit | `README.md:768-792` |

**Corrections to the coordinator inventory (from specialists):** the web lock file resolves Angular/CDK 22.3.0 and there are **7** web spec files, not 6 (`UX-report.md` §1; verified with `git ls-files 'web/*.spec.ts'`). `.dockerignore:14-15` references `.gitleaksignore` and `lefthook.yml`, which do not exist (`SEC-report.md`).

---

## 3. Current architecture (AS-IS)

Detailed C4 context/container views, the screening sequence and the dependency analysis are in `ARCH-report.md` §2–4.

```mermaid
flowchart LR
  Portal["Portal (Angular + nginx)"] -- "/api/v1 (Bearer)" --> Api
  Apps["Consumer apps (iHub, iHub AI, Integrity+)"] -- "REST /api/v1" --> Api
  Api["Radar.Api\nREST + EF Core + DbUp\nOutboxRelay · SearchResultsConsumer\nMaintenance · WebhookDispatcher"] --> DB[(SQL Server\nschema radar)]
  Api -- "outbox → radar.search.requested.*" --> K{{"Kafka (shared)"}}
  K --> W["Radar.Worker (C#)\nprofiles Http + Browser\nin one process"]
  K -. "python profile\n(no deployed consumer)" .-> P["workers/python\n(INTERPOL, PJ)"]
  W -- "completed / failed" --> K
  P -. "completed / failed" .-> K
  K --> Api
  W --> Blob[(Azure Blob\nevidences)]
  P -.-> Blob
  W --> Src["Public sources\n(HTTP / Chromium)"]
  W -. optional .-> Foundry["Azure AI Foundry"]
  Api -- "screening.completed\n(HMAC webhook)" --> Apps
```

Key properties (verified in code by ARCH, API and CODE):

- **Style:** modular monolith with asynchronous work distribution. Five .NET projects with an acyclic dependency graph enforced by architecture tests; the Python worker and the portal live outside `Radar.slnx`.
- **Flow:** `POST /screenings` (idempotency key) → planner selects sources per tenant → one `source_search` per source → outbox → Kafka topic per execution profile → worker executes with per-source semaphore, timeout and two attempts within a 270 s budget → result message → idempotent ingestion → screening closes `Completed`/`CompletedWithErrors` → signed webhook with leases and retries. Maintenance expires searches after 15 minutes.
- **Tenancy:** single shared database with EF global query filters on 8 entities; isolation is by tenant, not by application (SEC-005).
- **Deployment (QA only):** three containers on a shared VM, deployed sequentially by an external reusable workflow; no stg/prod yet (`README.md:708`).
- **Known limits declared by the repository** (`README.md:686-708`): webhook URL not validated against private IPs, Development grants all roles, outbox relay and maintenance assume one API instance, QA runs Development auth.

---

## 4. Repository coverage and inspection limitations

| Area | Coverage |
| --- | --- |
| .NET solution (`src/`, `tests/`) | Inspected by ARCH, CODE, API, SEC, PERF; scrapers sampled (sanctions lists, adverse media, SUNAT/Playwright), not all 40 read |
| Python worker (`workers/python`) | Inspected by ARCH, CODE, SEC, PERF |
| Portal (`web/`) | Inspected by UX (routes, pages, components, styles, nginx); some large components skimmed (`UX-report.md` §11) |
| CI/CD (`.github/`) | Inspected; the reusable workflows they call were **not** |
| Migrations | Initial schema, seed catalog, INTERPOL, PJ and users scripts read; most other scripts not read in full |
| Documentation | `README.md`, `CHANGELOG.md`, ADR 0001, comparison doc; `.pptx` not read |

**Not inspected (union of all reports):**

- External chassis `FvIntegrityAi.Chassis` 0.1.1 (JWT validation, security headers, health endpoints, Kafka consumer loop retry/DLQ/commit semantics).
- Reusable workflows `ey-org/fv-repository-workflow` (deploy flags, restart policy, `--shm-size`, healthcheck wiring) and IaC `fv-platform-iac`.
- QA runtime state, live VM, Azure SQL tier, real data volumes, Entra app registration.
- GitHub organisation settings (branch protection, required checks, secret scanning, push protection).
- External consumers (iHub, iHub AI, Integrity+) and their webhook receivers.
- EY corporate design system and `fv-integrity-ai-web`.
- **Nothing was executed:** no build, test run, SAST/SCA/container scan (no CVE list), browser/screen-reader check or load test. All capacity, memory and latency statements are *[Estimate]*.

Findings that depend on these areas are typed *Potential risk* or *Hypothesis* with reduced confidence.

---

## 5. Quality attribute assessment

Status values: **Met**, **Partial**, **Not met**, **[Pendiente]** (business value missing; cannot be assessed). Current repository values (15 minutes, `1536m`) are treated as references, not agreed requirements.

### Compatibilidad (Interoperability)

| # | Criterion (summary) | Status | Basis |
| --- | --- | --- | --- |
| 1 | Public, versioned contracts (REST + OpenAPI, signed webhooks, Kafka); no consumer accesses the DB | **Partial** | Versioned `/api/v1`, HMAC webhooks and Kafka topics exist and no consumer touches the DB; but OpenAPI is runtime-only and not committed, message/webhook schemas are undocumented and mirrors have drifted (API-012, API-013, API-025) |
| 2 | Breaking change → new version; old one kept for *[Pendiente]* | **[Pendiente]** | Deprecation period undefined; no breaking-change detection exists (API-012) |
| 3 | New consumer integrates by configuration only | **Partial** | Application, tenant links and webhook URL are configuration; limitations in webhook model and URL validation (SEC-002, API-016, see `API-report.md` §6) |
| 4 | RFC 9457 errors with `code` and `traceId`; single-language API | **Not met** | Problem details with `code` are in place, but contract text, `SearchStep` display strings and routes mix Spanish and English (API-007, CODE-005, CODE-006) |

### Fiabilidad (Reliability)

| # | Criterion (summary) | Status | Basis |
| --- | --- | --- | --- |
| 1 | A failing source does not block others; screening ends `CompletedWithErrors` | **Met** (by design) | Per-source searches, timeouts, partial completion (ARCH §2); not covered by tests (CODE-002) |
| 2 | No search stays `Pending`/`Running` indefinitely (15 min, to confirm) | **Partial** | Expiry exists, but INTERPOL searches always rely on it (ARCH-001); expiry by `created_at` lets stale requests still run (ARCH-002) |
| 3 | No accepted search lost on restarts; idempotent retries | **Partial** | Outbox, at-least-once delivery, idempotent ingestion and idempotency keys exist; head-of-line blocking (ARCH-003), Python poison loop (ARCH-004), no integration test proving it (CODE-003) |
| 4 | `/health/live` and `/health/ready` per component, used by deployment | **Partial** | API and C# worker expose them; no Docker `HEALTHCHECK`, deploy wiring unknown (PERF-012); Python worker exposes none |
| 5 | Availability SLA, RTO, RPO | **[Pendiente]** | Not defined |

### Mantenibilidad (Maintainability)

| # | Criterion (summary) | Status | Basis |
| --- | --- | --- | --- |
| 1 | Versioned agent instructions | **Not met** | None exist (CODE-018) |
| 2 | Architecture rules verified automatically in CI | **Met** | 33 ArchUnit rules in `Radar.ArchitectureTests`, run in CI |
| 3 | Relevant decisions recorded as ADRs | **Partial** | One ADR; ten ADR candidates identified (`ARCH-report.md` §8, ARCH-017) |
| 4 | Frequent extensions follow one documented pattern | **Met** | `ISourceScraper` + migration, enforced by catalog↔scraper tests; exception: Python sources (SEC-010) |
| 5 | Every change via PR with human review, green CI, conventional commits | **Partial** | CODEOWNERS, CI and PR-title check exist; branch protection/required checks not verifiable from the repository |
| 6 | Minimum complexity and coverage | **[Pendiente]** | Thresholds undefined; no coverage report published (CODE §5) |

### Eficiencia (Performance efficiency)

| # | Criterion (summary) | Status | Basis |
| --- | --- | --- | --- |
| 1 | `maxConcurrency`/`timeoutSeconds` respected; worker stays under memory cap, no `OOMKilled` | **Partial** | Limits are per process, not global (ARCH-006); memory under 1536m unmeasured with Chromium in the same cgroup (PERF-002) |
| 2 | Capacity N and p95 targets | **[Pendiente]** | Not defined; baseline plan in `PERF-report.md` §6 |
| 3 | Workers scale horizontally by profile; API single-instance limit documented | **Partial** | Consumer groups per profile exist, capped by 3 partitions (PERF-003); single-instance claim documented but contradicted by code (ARCH-007, see §9) |
| 4 | Per-client cache avoids re-querying a source within TTL | **Met** (by design) | Cache reuse by tenant/subject/source TTL (ARCH §2); not covered by integration tests |

### Usabilidad (Usability)

| # | Criterion (summary) | Status | Basis |
| --- | --- | --- | --- |
| 1 | Admin manages projects, clients, sources per client and users from the portal | **Met** | Admin pages exist for all four (UX §2); role-guard gaps for Operators (UX-004) |
| 2 | Source configuration applies to new searches without restart; exceptions documented | **Partial** | `maxConcurrency` needs a worker restart (PERF-016, merged into ARCH-006) and is not surfaced in the portal |
| 3 | Portal shows source status, `Skipped`/`Failed` reasons, findings and **downloadable evidences** | **Not met** | Evidences cannot be opened or downloaded (UX-001) |
| 4 | Accessibility level and task success rate | **[Pendiente]** | Level undefined (WCAG 2.2 AA proposed); many gaps already visible (UX-002, UX-003, UX-008, UX-010) |

### Seguridad (Security)

| # | Criterion (summary) | Status | Basis |
| --- | --- | --- | --- |
| 1 | Entra ID on every endpoint; no Development auth in deployed environments | **Not met** | QA runs Development auth (SEC-001) |
| 2 | Tenant isolation verified automatically, including real SQL Server | **Not met** | Architecture tests check filters are declared; no SQL Server integration tests (CODE-003); isolation is by tenant, not application (SEC-005) |
| 3 | No secrets in code, images or logs | **Partial** | Managed identity and external secrets in place; third-party credentials committed in a migration (SEC-004); Python falls back to the development storage key (SEC-016) |
| 4 | HMAC-signed webhooks; SSRF validation of URLs | **Partial** | HMAC met; SSRF not validated (SEC-002) |
| 5 | No fixable HIGH/CRITICAL in images/dependencies; weekly findings closed within *[Pendiente]* | **Partial** | Trivy release gate exists but is bypassed on hotfix branches (SEC-009); Python image and deps unscanned (SEC-010); closure SLA *[Pendiente]* |
| 6 | Audit trail of who queried which subject; retention/deletion | **Not met** (trail) / **[Pendiente]** (retention) | No query audit trail (SEC-007) |

**Totals (29 criteria):** Met 5 · Partial 13 · Not met 6 · *[Pendiente]* 5 (Compat-2, Rel-5, Maint-6, Eff-2, Usab-4). Security-6 is counted as Not met (no audit trail) and also carries a *[Pendiente]* retention value.

**Supporting attributes** (assessed only as support, per the audit charter): *Testability* is the main enabler missing for Reliability and Security (§10). *Observability* lacks metrics/alerts for outbox age, consumer lag and expiries (ARCH-011). *Deployability* depends on external workflows that were not inspected.

---

## 6. Findings and technical debt register

### 6.1 De-duplication

Duplicates were merged into a primary ID; the higher severity of the group was kept. Related (not duplicate) findings stay separate and cross-referenced.

| Primary | Merged duplicates | Note |
| --- | --- | --- |
| SEC-001 | API-023 | Severity conflict: SEC Critical vs API High → **Critical** kept, because Security AC1 explicitly forbids Development auth in deployed environments |
| SEC-002 | API-001 | Webhook SSRF |
| ARCH-001 | PERF-001, API-022 | INTERPOL without consumer |
| CODE-003 | ARCH-016, SEC-006 | No integration tests; API-012 kept separately for the OpenAPI/contract-test part |
| SEC-010 | CODE-001, ARCH-014 | Python worker outside CI/CD and supply chain |
| API-013 | ARCH-005, CODE-012 | Hand-mirrored contracts |
| API-007 | CODE-005 | Spanish contract text |
| CODE-006 | API-017 | Vocabulary drift |
| ARCH-003 | PERF-009 | Outbox blocking/serial publish |
| ARCH-004 | CODE-013 | Python poison message |
| ARCH-006 | PERF-016 | `maxConcurrency` per process, restart needed |
| API-003 | PERF-019 | Webhook retry/sequential delivery |
| API-010 | UX-016 | Unpaginated/truncated admin lists |
| API-025 | PERF-007 | Unpaginated results, polling cost |
| SEC-013 | UX-022 | nginx headers/CSP |
| SEC-018 | ARCH-013 | Foundry data policy |
| API-018 | UX-026 | Documentation inconsistencies |

**Contradiction recorded:** ARCH-007 (Hypothesis) finds that the outbox relay and maintenance use `UPDLOCK/READPAST` and leases that look multi-instance safe, while `README.md:707` states they assume a single API instance (also noted in `PERF-report.md` §7). This is not resolved by reading code; it becomes stakeholder decision D-14 with a two-instance integration test as the deciding evidence.

### 6.2 Critical and High findings (full Finding format)

#### SEC-001 — QA runs Development authentication (full impersonation)
| Field | Value |
| --- | --- |
| ID | SEC-001 (merges API-023) |
| Title | QA runs Development authentication (full impersonation) |
| Type | Confirmed defect (repository documentation and code; QA runtime not probed) |
| Severity | **Critical** |
| Confidence | High |
| Evidence | `README.md:811-813` (QA `APP_ENV_API` uses `ASPNETCORE_ENVIRONMENT=Development`; any caller enters as `radar-dev-local` with all roles); `src/Radar.Api/RadarApiConfiguration.cs:88-107` (Development scheme selected when `Jwt:Enabled` is off in Development); `src/Radar.Api/Infrastructure/Security/DevelopmentAuthenticationHandler.cs` (application and roles chosen by request headers); `web/nginx.conf.template:10-24` (`/api/` proxied); Swagger enabled in Development |
| Impact | Anyone reaching QA reads all tenants' screenings and evidences, creates screenings and uses `Tenants.Manage`/`Sources.Manage` (webhooks, source settings), chaining into SEC-002/SEC-003. CWE-306/285; OWASP A01/A07; API2/API5:2023 |
| Affected QAs | Security (AC1), Compatibility |
| Recommendation | Run QA with a non-Development environment and `Jwt:Enabled=true`; add a startup guard that refuses the Development scheme unless an explicit local-only flag is set and the host is loopback; disable or protect Swagger in QA; until then restrict network access to QA; treat QA data as potentially disclosed if it holds real subjects |
| Effort | S (config + guard) to M (Entra registration) |
| Acceptance criteria | Unauthenticated and spoofed-header requests to every QA endpoint return 401; a test proves the Development handler cannot register outside local; no deployed target uses `Development` |
| Related findings | SEC-002, SEC-003, SEC-014 |

#### SEC-002 — Webhook URL validation allows SSRF to private/internal addresses
| Field | Value |
| --- | --- |
| ID | SEC-002 (merges API-001) |
| Title | Webhook URL validation allows SSRF to private/internal addresses |
| Type | Confirmed defect (documented as a known limit) |
| Severity | **High** |
| Confidence | High |
| Evidence | `src/Radar.Api/Notifications/WebhookUrls.cs:12-21` (only scheme/userinfo checks); `src/Radar.Api/RadarApiConfiguration.cs:186-192` (dispatcher handler without `ConnectCallback`); `src/Radar.Api/Admin/AdminRules.cs:69-83`; `WebhookDispatcher.cs` stores exception text in `LastError`; reusable control `src/Radar.Sources/Web/PublicAddressPolicy.cs:13-64` |
| Impact | A `Tenants.Manage` holder (anyone in QA, see SEC-001) can make Radar POST signed payloads to internal hosts, cloud metadata (169.254.169.254) or itself and read errors back (response oracle); DNS rebinding unmitigated. CWE-918; OWASP A10; API7:2023 |
| Affected QAs | Security (AC4), Compatibility |
| Recommendation | Reuse `PublicAddressPolicy` in a `ConnectCallback` (resolve once, validate, connect to the validated IP); keep redirects off; https-only outside Development; store a sanitized error code; optional per-application allow-list |
| Effort | S–M |
| Acceptance criteria | Tests reject loopback, RFC 1918, link-local, metadata, IPv6-mapped/NAT64 forms and a rebinding host; redirects not followed; `LastError` carries no remote text |
| Related findings | SEC-001, SEC-003, API-003 |

#### ARCH-001 — Active Python-profile source (INTERPOL) has no deployed consumer
| Field | Value |
| --- | --- |
| ID | ARCH-001 (merges PERF-001, API-022) |
| Title | Active Python-profile source (INTERPOL) has no deployed consumer |
| Type | Confirmed defect in repository deploy configuration; QA runtime not probed |
| Severity | **High** |
| Confidence | High for the repository; Medium for QA (the worker could be run outside this repo's CD) |
| Evidence | `src/Radar.Api/Resources/Db/Migration/V20261201000700__interpol_source.sql:10` (`Python`, active); `.github/workflows/cd.yml:40-49` (publishes api, worker, web only); `SearchPlanner.cs`/`SourceSelection.cs` do not check consumer availability; `README.md:75,648-650` vs `workers/python/README.md:15` |
| Impact | Every screening that includes INTERPOL waits for the 15-minute expiry and ends `CompletedWithErrors`; webhooks are delayed for consumers. Admin PATCH can activate any Python source (same trap documented for PJ, `README.md:426`) |
| Affected QAs | Reliability (AC2), Compatibility, Usability |
| Recommendation | Decide (D-1): deploy the Python worker through CD (after SEC-010) **or** deactivate Python sources until it is; add a planner guard (per-profile consumer flag or heartbeat) that marks such searches `Skipped` with a reason |
| Effort | S (decision + deactivation) / M (CD + guard) |
| Acceptance criteria | A screening including a Python source completes on the normal path in QA, or the source is `Skipped` immediately with a clear reason; a test fails if an active source's profile has no declared consumer |
| Related findings | ARCH-002, SEC-010, PERF-003 |

#### API-011 — `GET /me/projects` exposes all applications and tenants to any Radar role
| Field | Value |
| --- | --- |
| ID | API-011 |
| Title | `GET /me/projects` exposes all applications and tenants to any Radar role |
| Type | Potential risk |
| Severity | **High** |
| Confidence | Medium (intent may be portal-only) |
| Evidence | `src/Radar.Api/Admin/MeController.cs:38-41` (policy `ReadCatalog`); query `MeController.cs:43-56` selects every active application and its tenants with no filter on the caller (line 45); no tenant scoping attribute |
| Impact | A machine client with only `Screenings.Read` can enumerate other applications and client names/codes, contradicting tenant isolation expectations |
| Affected QAs | Security, Compatibility |
| Recommendation | Restrict to portal users or to the caller's linked tenants; consider renaming to `/me/applications` with an alias |
| Effort | S |
| Acceptance criteria | A machine token without `Tenants.Manage` sees only its own application and linked tenants; covered by a test |
| Related findings | SEC-005, CODE-006 |

#### API-012 — No committed OpenAPI contract and no contract tests
| Field | Value |
| --- | --- |
| ID | API-012 |
| Title | No committed OpenAPI contract and no contract or integration tests |
| Type | Confirmed defect |
| Severity | **High** |
| Confidence | High |
| Evidence | OpenAPI generated only at runtime; no committed document or linter; `tests/Radar.ArchitectureTests/.../EndpointTests.cs:55` checks routes/attributes only; `Directory.Packages.props:31,32,35` declare Testcontainers/Mvc.Testing/JsonSchema.Net with no `*.csproj` reference; `README.md:823-825`; `.github/workflows/ci.yml:22` |
| Impact | Breaking changes reach consumers undetected; Compatibility AC1–3 cannot be demonstrated |
| Affected QAs | Compatibility, Reliability, Maintainability |
| Recommendation | Generate and commit OpenAPI at build time; CI breaking-change diff; JSON Schemas for webhook and Kafka messages; provider contract tests (see `API-report.md` §8 and §10 here) |
| Effort | L |
| Acceptance criteria | CI fails on an OpenAPI breaking diff; contract tests for idempotency, error shapes, pagination, webhook signing and Kafka round-trip run in CI |
| Related findings | CODE-003, API-013, API-014 |

#### CODE-002 — The core orchestration code has no unit tests
| Field | Value |
| --- | --- |
| ID | CODE-002 |
| Title | The core orchestration code has no unit tests |
| Type | Confirmed defect |
| Severity | **High** |
| Confidence | High |
| Evidence | `git grep -w` over `tests/` finds no use of `SearchExecutor` (only an assembly anchor, `Codebase.cs:16`), `SearchResultsIngestor`, `ScreeningCancellation`, `OutboxRelay`, `WebhookDispatcher`, `SafeWebFetcher`, `RequestContextFilter`; sources `src/Radar.Execution/SearchExecutor.cs:30-164`, `src/Radar.Api/Results/SearchResultsIngestor.cs:46-165`, `src/Radar.Api/Screening/ScreeningService.cs:55-158` |
| Impact | The code that guarantees no lost search, idempotency, expiry and retry is the least protected; AI-assisted changes have no safety net |
| Affected QAs | Reliability, Maintainability |
| Recommendation | Focused tests with `ManualTimeProvider` and fake stores: retry/timeout/budget, ingestion (duplicate, out-of-order, mismatched), expiry, cancellation, webhook retry |
| Effort | M |
| Acceptance criteria | Each listed class has tests for success, failure, retry and idempotent re-delivery; coverage of these namespaces reported in CI |
| Related findings | CODE-003, CODE-009 |

#### CODE-003 — No integration tests; integration plumbing is dangling
| Field | Value |
| --- | --- |
| ID | CODE-003 (merges ARCH-016, SEC-006) |
| Title | No integration tests exist; the integration plumbing is dangling |
| Type | Confirmed defect |
| Severity | **High** |
| Confidence | High |
| Evidence | `src/Radar.Api/Radar.Api.csproj:34` (`InternalsVisibleTo Radar.IntegrationTests`, project absent from `Radar.slnx`); `.github/workflows/ci.yml:22` (`Category!=Integration`); `Directory.Packages.props:29-39` (unreferenced test packages) |
| Impact | Tenant isolation, EF mappings, DbUp migrations, outbox and the HTTP pipeline are not tested against real SQL Server; Security AC2 not met; the CI filter would hide integration tests if added |
| Affected QAs | Security (AC2), Reliability, Maintainability |
| Recommendation | Create `tests/Radar.IntegrationTests` with Testcontainers (SQL Server; Kafka and Azurite as needed), run it in the PR pipeline and **remove the category exclusion** so integration tests execute on the runner |
| Effort | M |
| Acceptance criteria | The integration project runs on every PR and covers tenant filters, migrations and one full screening flow; no filter excludes it |
| Related findings | CODE-002, API-012, SEC-005, ARCH-007 |

#### PERF-002 — Worker OOM / Chromium crash risk inside a single 1536m cgroup
| Field | Value |
| --- | --- |
| ID | PERF-002 |
| Title | Worker OOM / Chromium crash risk inside a single 1536m cgroup |
| Type | Potential risk |
| Severity | **High** |
| Confidence | Medium (deploy flags are external) |
| Evidence | `README.md:792` (only documented limit), `README.md:816` (OOMKilled note); `src/Radar.Sources/Browser/PlaywrightBrowserProvider.cs:81-87` (no `--disable-dev-shm-usage`); `src/Radar.Worker/Dockerfile` (no GC settings); `src/Radar.Sources/Peru/SunatScraper.cs:183` (full-page PNG in memory) |
| Impact | Default .NET heap cap (75 % of the cgroup) leaves little room for Chromium and native memory; an OOM kills Http and Browser profiles together on a no-swap VM; default `/dev/shm` can crash Chromium *[Estimate]* |
| Affected QAs | Efficiency (AC1), Reliability |
| Recommendation | Set a GC heap hard limit for the worker, `--shm-size` or `--disable-dev-shm-usage`, measure peak RSS (baseline B3), document the actual deploy flags |
| Effort | S |
| Acceptance criteria | Soak test at the agreed load completes with zero `OOMKilled` and no Chromium crash; flags documented |
| Related findings | PERF-004, PERF-008, ARCH-009 |

#### UX-001 — Evidence cannot be opened or downloaded from the portal
| Field | Value |
| --- | --- |
| ID | UX-001 |
| Title | Evidence cannot be opened or downloaded from the portal |
| Type | Confirmed defect |
| Severity | **High** |
| Confidence | High |
| Evidence | `web/src/app/core/api/radar-api.ts:170-174` (`evidence()` unused by pages); `web/src/app/entities/labels.ts:125-128` (`evidenceFileName()` used only by its spec); `web/src/app/entities/radar.models.ts:199-216`; `web/src/app/pages/screening-detail/screening-detail-page.html:168-232` renders nothing from `evidences` |
| Impact | The product promise of auditable evidences is not delivered in the UI; Usability AC3 not met |
| Affected QAs | Usability (AC3) |
| Recommendation | List evidences per source/finding and download them through the authenticated API client with the expected file name; handle 404/expired evidence |
| Effort | S |
| Acceptance criteria | Each evidence of a completed screening is listed and downloads with the expected name; keyboard operable; actionable error message; unit test for download and error |
| Related findings | UX-024 |

#### UX-002 — Dialogs, drawer and menus lack focus management and keyboard handling
| Field | Value |
| --- | --- |
| ID | UX-002 |
| Title | Dialogs, drawer and menus lack focus management and keyboard handling |
| Type | Confirmed defect |
| Severity | **High** |
| Confidence | High |
| Evidence | `sources-page.ts:185-211` (`aria-modal` without label, Escape, initial focus, trap or restore); `tenants-page.ts:147-149`; `app-shell.ts:24-66`; `new-screening-page.ts:86-87`; no `.focus(` or `cdkTrapFocus` in `web/src` |
| Impact | Keyboard and screen-reader users tab behind modals, lose their place and cannot dismiss with Escape (WCAG 2.1.2, 2.4.3, 2.4.11, 4.1.2) |
| Affected QAs | Usability (AC4) |
| Recommendation | One CDK-based Dialog/Drawer/Menu with initial focus, trap, Escape, focus restore, `aria-labelledby` and inert background |
| Effort | M |
| Acceptance criteria | Keyboard-only walkthrough passes (focus in, cycle, Escape, return to trigger, title announced); automated test per component |
| Related findings | UX-003, UX-014, UX-018, UX-019, UX-027 |

### 6.3 Full register (107 consolidated findings)

Sorted by severity, then specialist. Full fields (impact, recommendation, acceptance criteria, related findings) are in the specialist report named by the ID prefix. "Merged duplicates" lists IDs folded into the row.

| ID | Title | Type | Severity | Confidence | Key evidence | Affected QAs | Effort | Merged duplicates |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| SEC-001 | QA runs Development authentication (full impersonation) | Confirmed defect (repository docs and code; QA runtime not probed) | Critical | High | `README.md:811-813` (QA runs `ASPNETCORE_ENVIRONMENT=Development`; "anyone who reaches the API enters as `radar-dev-local` with all roles"); … | Compatibility, Security | S | API-023 |
| API-011 | `GET /me/projects` exposes all applications and tenants to any Radar role | Potential risk | High | Medium | `src/Radar.Api/Admin/MeController.cs:38-41` exposes `GET projects` with policy `ReadCatalog`; … | Compatibility, Security | S | — |
| API-012 | No committed OpenAPI contract and no contract or integration tests | Confirmed defect | High | High | OpenAPI is generated at runtime only (Asp.Versioning + chassis); … | Compatibility, Reliability, Maintainability | L | — |
| ARCH-001 | Active Python-profile source (INTERPOL) has no deployed consumer | Confirmed defect (repository deploy config); QA runtime not probed | High | High | `src/Radar.Api/Resources/Db/Migration/V20261201000700__interpol_source.sql:10` (`execution_profile='Python'`, `is_active=1`); … | Compatibility, Reliability, Usability | S | PERF-001, API-022 |
| CODE-002 | The core orchestration code has no unit tests | Confirmed defect | High | High | `git grep -w` over `tests/` returns no usage of `SearchExecutor` (except `Codebase.cs:16` as assembly anchor) … | Reliability, Maintainability | M | — |
| CODE-003 | No integration tests exist; the integration plumbing is dangling | Confirmed defect | High | High | `src/Radar.Api/Radar.Api.csproj:34` `InternalsVisibleTo Radar.IntegrationTests` (no such project in `Radar.slnx`); … | Reliability, Maintainability, Security | M | ARCH-016, SEC-006 |
| PERF-002 | Worker OOM / Chromium crash risk inside a single 1536m cgroup | Potential risk | High | Medium | `README.md:792` (only documented limit, `MEMORY_LIMIT_WORKER=1536m`), `README.md:816` (OOMKilled note); … | Reliability | S | — |
| SEC-002 | Webhook URL validation allows SSRF to private/internal addresses | Confirmed defect | High | High | `src/Radar.Api/Notifications/WebhookUrls.cs:12-21` (only https, or http on loopback, no userinfo); … | Reliability, Security | S-M | API-001 |
| UX-001 | Evidence cannot be opened or downloaded from the portal | Confirmed defect | High | High | `web/src/app/core/api/radar-api.ts:170-174` (`evidence()` unused by any page); `web/src/app/entities/labels.ts:125-128` (`evidenceFileName()` only used by its spec); … | Usability | S | — |
| UX-002 | Dialogs, drawer and menus lack focus management and keyboard handling | Confirmed defect | High | High | `sources-page.ts:185-211` (`role="dialog" aria-modal="true"` on a `<form>`, no `aria-labelledby`, no Escape handler, no initial focus, no focus trap/return; … | Usability | M | — |
| API-002 | No webhook secret rotation or key identifier | Potential risk | Medium | High | One `webhook_secret_ref` column per application (`src/Radar.Api/Resources/Db/Migration/V20261201000000__initial_schema.sql:23-24`); … | Compatibility, Reliability, Security | M | — |
| API-003 | Webhook retry policy is undifferentiated and can block other deliveries | Confirmed defect | Medium | High | Max 8 attempts, batch 20, timeout 10 s (`src/Radar.Api/Notifications/WebhookOptions.cs:16-22`); … | Reliability | M | PERF-019 |
| API-004 | No way to inspect, replay or alert on failed webhook deliveries | Potential risk | Medium | High | After attempts are exhausted the delivery is marked `Failed` and is not claimed again, since only `status = N'Pending'` rows are claimed … | Reliability, Maintainability, Usability | M | — |
| API-005 | Webhook payload is unversioned, has only relative links and one fixed endpoint per application | Potential risk | Medium | High | The envelope is `WebhookEvent(Id, Type, OccurredAt, Tenant, Data)` with no version field (`src/Radar.Api/Notifications/WebhookEvents.cs:17`); … | Compatibility, Maintainability | M | — |
| API-007 | API contract text is in Spanish (violates the single-language criterion) | Confirmed defect | Medium | High | Spanish OpenAPI summaries/remarks (`ScreeningsController.cs:22-37`, DTO `<param>` docs such as `UserView.cs`, `ExecutionView.cs`) … | Compatibility, Maintainability, Usability | M | CODE-005 |
| API-009 | API version hard-coded in generated links | Potential risk | Medium | High | Literal `/api/v1/...` strings in `src/Radar.Api/Screening/ScreeningPaths.cs:6,8,10` and `src/Radar.Api/Admin/AdminPaths.cs:6,8`, plus … | Compatibility, Maintainability | S | — |
| API-010 | Unpaginated admin lists and silent truncation in the web client | Confirmed defect | Medium | High | `GET /admin/sources` returns `IReadOnlyList<SourceAdminView>` (`src/Radar.Api/Admin/AdminSourcesController.cs:19-20`) … | Compatibility, Reliability, Usability | S | UX-016 |
| API-013 | Hand-written TypeScript and Python mirrors have drifted from the C# contracts | Confirmed defect | Medium | High | TypeScript: `Screening` has no `links` (`web/src/app/entities/radar.models.ts:169-179` vs `ScreeningResponse.Links`, `src/Radar.Api/Screening/ScreeningContracts.cs:53`); … | Compatibility, Reliability, Maintainability | M | ARCH-005, CODE-012 |
| API-014 | Kafka `schemaVersion` is checked by strict equality and `event-type` is never validated | Potential risk | Medium | High | `SearchRequestConsumer.cs:43`, `SearchResultsConsumer` (completed/failed) compare `SchemaVersion == Current`; Python `parse_request` accepts a missing version; … | Compatibility, Reliability | M | — |
| API-015 | No optimistic concurrency on admin mutations | Potential risk | Medium | Medium | Mutating admin endpoints are `PATCH`/`PUT` at `src/Radar.Api/Admin/AdminApplicationsController.cs:70,86,108`, `AdminTenantsController.cs:69`, … | Reliability, Usability | M | — |
| API-019 | No rate limiting or `Retry-After` on the API | Potential risk | Medium | Medium | Absence: searched `src/**/*.cs` for `RateLimit\|RetryAfter\|Retry-After` and found hits only in `Radar.Sources` (`src/Radar.Sources/SourceHttp.cs:83-94`, … | Reliability, Security | M | — |
| API-025 | `GET /screenings/{id}/results` is unpaginated with opaque, undocumented payload schemas | Potential risk | Medium | Medium | `GET {id}/results` is declared at `src/Radar.Api/Screening/ScreeningsController.cs:112-117` and returns `ScreeningResultsResponse` … | Compatibility | M | PERF-007 |
| ARCH-002 | Expiry is by `created_at`; stale requests are still executed; no cancel signal | Potential risk | Medium | Medium | `src/Radar.Api/Screening/MaintenanceService.cs:63-66` (expires on `CreatedAt <= deadline`); … | Reliability, Efficiency | M | — |
| ARCH-003 | Outbox head-of-line blocking and Kafka produce inside a DB transaction | Potential risk | Medium | High | `src/Radar.Api/Infrastructure/Messaging/OutboxRelay.cs:75-127` (produce within the open transaction holding `UPDLOCK`) … | Reliability, Efficiency | M | PERF-009 |
| ARCH-004 | Poison-message handling is inconsistent and unbounded in the Python worker | Potential risk | Medium | Medium | `workers/python/radar_worker/kafka_io.py:81-88` (on result-publish failure, seek back and retry forever, no cap/DLQ); … | Reliability | S | CODE-013 |
| ARCH-006 | `maxConcurrency` is per process, not global | Potential risk | Medium | High | `src/Radar.Execution/SearchExecutor.cs:23` (`_limits`) and `:39` (`SemaphoreSlim` created from the first request's `MaxConcurrency`); … | Reliability, Efficiency | M | PERF-016 |
| ARCH-009 | Http and Browser profiles run in one worker process/image | Potential risk | Medium | Medium | `src/Radar.Worker/Dockerfile:18-20` (Chromium with `--with-deps`); `WorkerOptions.cs` 3 Http loops + 1 Browser; … | Reliability, Efficiency | S | — |
| ARCH-011 | Observability gaps for the asynchronous pipeline | Potential risk | Medium | Low | Positive: trace context is propagated by the API outbox (`src/Radar.Api/Infrastructure/Messaging/OutboxRelay.cs:169-175`, … | Reliability | M | — |
| ARCH-015 | Source-name encoding corruption (mojibake) | Confirmed defect | Medium | High | `src/Radar.Sources/ServiceCollectionExtensions.cs:90-91` Contraloría names appear as `"ContralorÃ­a â€“ Sanciones Ley 29622"` (double-encoding + BOM). Catalog tests do … | Compatibility, Usability | S | — |
| CODE-004 | Spanish and English are mixed in code-level text | Confirmed defect | Medium | High | About 69 `.cs` files under `src` contain Spanish accents. Examples: validation messages `AdminRules.cs:26,37,84,98`; `ScreeningInput.cs:55,64,71,92`; … | Compatibility, Maintainability, Usability | M | — |
| CODE-006 | Domain vocabulary drifts between several terms | Confirmed defect | Medium | High | Application/channel/project: `CatalogEntities.cs:21`, `AdminApplicationsController.cs:11`, `MeController.cs:38`, `ProjectView.cs:3`, `ProjectTenantView.cs:3`; … | Compatibility, Maintainability, Usability | M | API-017 |
| CODE-008 | Duplicated JSON-reading helpers and small utilities | Confirmed defect | Medium | High | Same "string property → trimmed or null" helper copied in `OsceScraper.cs:181`, `IndecopiScraper.cs:178`, `SocrataScraper.cs:160`, `SecopScraper.cs:150`, … | Maintainability | S | — |
| CODE-009 | Long methods and large classes with several responsibilities | Potential risk | Medium | Medium | `AdverseMediaScraper.SearchAsync` lines 56-178 (about 120) and the class is 553 lines; … | Maintainability | M | — |
| CODE-010 | Static-analysis and format gates are minimal for .NET | Recommendation | Medium | Medium | `Directory.Build.props:3-8` has no `AnalysisLevel`, `AnalysisMode` or `EnforceCodeStyleInBuild`; no `.globalconfig`; … | Maintainability | S | — |
| CODE-018 | No written coding standards or agent instructions for a team working with AI | Recommendation | Medium | High | No `AGENTS.md`, `.github/copilot-instructions.md` or `CLAUDE.md` (`00-inventory.md` §10); conventions exist only as `.editorconfig` and architecture tests; … | Maintainability | S | — |
| CODE-019 | Web has no ESLint and very large single-file components | Potential risk | Medium | Medium | `web/package.json` has no lint script and no ESLint config in `git ls-files`; … | Maintainability, Usability | M | — |
| PERF-003 | Head-of-line blocking and low parallelism in worker consumer loops | Potential risk | Medium | High | `src/Radar.Execution/Messaging/SearchRequestConsumer.cs:51-76` (execute then publish, sequential per loop); … | — | M | — |
| PERF-004 | Whole-body downloads and in-memory sanctions caches are unbounded | Potential risk | Medium | Medium | `src/Radar.Sources/SourceHttp.cs:24-27,46-48` (reads full body to string/byte[], no size cap); … | Reliability | M | — |
| PERF-005 | Linear fuzzy scan per search over all list entries | Potential risk | Medium | Medium | `src/Radar.Sources/Sanctions/SanctionsScreener.cs:39,48-50` (loops all entries and names; `NameSimilarity.MayMatch` only as prefilter); … | — | M | — |
| PERF-006 | No Docker log rotation; disk headroom and image churn | Potential risk | Medium | High | internal QA VM snapshot (not published), values withheld (Docker log rotation and image housekeeping not evidenced; disk 29 GB, 16 GB free); … | — | S | — |
| PERF-008 | Radar added to a shared VM without known limits, no swap, shared Kafka | Potential risk | Medium | Medium | internal QA VM snapshot (not published), values withheld (4.5 GiB available, no swap, neighbours' limits unknown; Radar not deployed at snapshot time); … | — | S | — |
| PERF-015 | No performance tests, baseline, or capacity target | Recommendation | Medium | High | absence claim, from two searches: directory listing of `tests/` (only `Radar.ArchitectureTests`, `Radar.UnitTests`) and a grep of `tests/` for … | — | M | — |
| SEC-003 | Source `settings` are admin-controlled, with unrestricted outbound HTTP and are returned in clear | Confirmed defect | Medium | High | `src/Radar.Api/Admin/AdminRules.cs:~122-134` and `SourceAdministration.cs:62-64` (settings JSON accepted with no URL allow-list); … | Reliability, Security | M | — |
| SEC-004 | Third-party credentials committed in a migration | Confirmed defect | Medium | High | `src/Radar.Api/Resources/Db/Migration/V20261203000200__peru_more_sources.sql:11,14` (INDECOPI `password` and `clientSecret`, values masked here: `<masked>`); … | Security | S | — |
| SEC-005 | Isolation is by tenant only, not by application | Potential risk | Medium | Medium | `src/Radar.Api/Infrastructure/Persistence/RadarDbContext.cs:~183-258` (global filter `TenantId == CurrentTenantId`; `Guid.Empty` when no tenant); … | Maintainability, Security | M | — |
| SEC-007 | No audit trail of subject queries; retention and deletion undefined | Potential risk | Medium | Medium | No audit component found in `src/`; logs scope application and tenant only; … | Security | M | — |
| SEC-008 | Portal user linking by unverified email claim | Hypothesis | Medium | Low | `src/Radar.Api/Infrastructure/Security/PortalUserClaimsTransformation.cs:16` (email claims `email`, `preferred_username`, `upn`), `:30` (first non-empty claim used) … | Security | S-M | — |
| SEC-009 | Hotfix branches disable the Trivy gate | Confirmed defect | Medium | High | `.github/workflows/cd.yml:8` (trigger includes `hotfix/**`), `:27` (`fail-on-vulnerable: ${{ !startsWith(github.ref, 'refs/heads/hotfix/') }}`) … | Security | S | — |
| SEC-010 | Python worker outside dependency, image and scan governance | Confirmed defect | Medium | High | `workers/python/pyproject.toml:10-14` (lower bounds only: confluent-kafka>=2.5, azure-storage-blob>=12.22, curl_cffi>=0.7; no lock); … | Reliability, Maintainability, Security | M | CODE-001, ARCH-014 |
| SEC-011 | No SAST, secret scanning, SBOM or provenance evidenced | Recommendation | Medium | Medium | Absence evidence: case-insensitive search for `codeql\|gitleaks\|sbom\|attest` in `.github/workflows/*.yml` (ci, cd, deploy, security) returned no match. … | Security | M | — |
| SEC-015 | Kafka without evidenced authentication/TLS; message trust | Hypothesis | Medium | Low | `README.md:799` (QA `Kafka__BootstrapServers` with a plain broker port); `compose.yaml` PLAINTEXT; … | Security | M | — |
| UX-003 | Invalid or incomplete ARIA widget patterns (listbox, option, tabs) | Confirmed defect | Medium | High | `new-screening-page.ts:87,104-108`, `tenants-page.ts:299,316-324`: `role="listbox" aria-multiselectable` wraps a search `input`, buttons and `label`+checkbox rows … | Usability | M | — |
| UX-004 | Role-based UI is cosmetic: no route guards; admin actions shown to Operators | Confirmed defect | Medium | High | `app.routes.ts:3-50` (no `canActivate`/`canMatch`); `app-shell.ts:87-113` hides admin links only; … | Usability, Security | S | — |
| UX-005 | Detail page polls forever on persistent errors, without back-off | Confirmed defect | Medium | High | `screening-detail-page.ts:193-218`: on any error `refresh()` falls through to `schedule(id)`, and `schedule()` re-arms while `screening() === null` (e.g. 404/403/401 … | Reliability, Efficiency | S | — |
| UX-007 | Destructive and high-impact actions have inconsistent or no confirmation | Confirmed defect | Medium | High | `sources-page.ts:637` (native `confirm()` for deleting a catalogue source; not themeable/accessible-consistent); … | Reliability, Usability | S | — |
| UX-008 | Focus indicator relies on a semi-transparent `box-shadow` (contrast and forced-colors risk) | Hypothesis | Medium | Low | `shared/styles/_base.scss:31-34` (`:focus-visible { outline: none; box-shadow: var(--focus-ring) }`) and `_tokens.scss:37` (`0 0 0 3px rgba(11,92,173,.45)`); … | Usability | S | — |
| UX-010 | No skip link, route-change announcements or live-region loading states | Confirmed defect | Medium | Medium | `app-shell.ts:14-141`: nav of up to 8 links precedes `<main>` with no skip link and no `id` target (WCAG 2.4.1 Level A); … | Usability | S | — |
| UX-011 | Clickable table rows and non-semantic interactivity | Confirmed defect | Medium | High | `integration-page.ts:183` (`<tr (click)="pickTenant(t)">`: no tabindex, role or key handler); … | Usability | S | — |
| UX-013 | Responsive behaviour hides data and does not adapt navigation | Confirmed | Medium | Medium | `web/src/app/pages/sources/sources-page.ts` hides "Actualizada", "Sujetos" and "Requiere" below **1 500 px** (`.hide-xl` media query at … | Usability | M | — |
| UX-014 | No shared UI kit: duplicated styles/logic, hard-coded values and oversized components | Confirmed defect | Medium | High | Table card/pager/icon-button/toolbar CSS repeated in `screenings-page.ts:103-233`, `web/src/app/pages/executions/executions-page.ts:139-263` (`.toolbar` at 140, … | Maintainability, Usability | L | — |
| UX-017 | Error handling is inconsistent: raw messages, no retry, swallowed failures | Confirmed defect | Medium | Medium | `radar-api.ts:182-188` (`errorMessage` shows server `detail`/`title` or `Error {status}: {statusText}`; … | Reliability, Usability | M | — |
| UX-019 | Adopt a shared component foundation (decision required) | Recommendation | Medium | Medium | `@angular/cdk` declared but not used: `web/package.json:19` (no `@angular/cdk` import found by grep over `web/src/app`); … | Compatibility, Maintainability, Usability | L | — |
| UX-023 | Thin front-end test coverage and no accessibility automation | Potential risk | Medium | High | 7 spec files / 24 `it()` (`web/src/**/*.spec.ts`); no specs for `app-shell`, `auth.service`, `sources-page`, `executions-page`, `users-page`, `integration-page`, … | Maintainability, Usability | M | — |
| UX-024 | Results presentation hides severity and omits finding data | Confirmed | Medium | Medium | `screening-detail-page.html:141-232`: each source is a collapsed `<details class="source">` (closed by default), ordered as the API returns; … | Usability | M | — |
| UX-027 | Context switcher (project/client) is not keyboard/screen-reader complete and discards work | Confirmed defect | Medium | Medium | `app-shell.ts:24-66`: no Escape/outside click/focus management, selecting a project does not close the panel (`:47`) … | Usability, Security | M | — |
| API-006 | Only one event type; cancellation and expiry are indistinguishable | Recommendation | Low | High | The only event type constant is `screening.completed` (`src/Radar.Api/Notifications/WebhookEvents.cs:40`). `ScreeningCompletion.TryCompleteAsync` … | Compatibility, Usability | S | — |
| API-008 | `POST /admin/users` returns a `Location` that responds 404 | Confirmed defect | Low | High | `src/Radar.Api/Admin/AdminUsersController.cs:36` returns `Created($"/api/v1/admin/users/{user.Id}", user)`; the controller declares only `[HttpGet]` (line 18) … | Compatibility, Usability | S | — |
| API-016 | Idempotency scope is narrow and key policy is undocumented | Recommendation | Low | Medium | The header is read only in `src/Radar.Api/Screening/ScreeningsController.cs:19,49` (absence: searched `src/Radar.Api/**/*Controller.cs` for `IdempotencyKeyHeader`, only … | Reliability, Usability | S | — |
| API-018 | README endpoint table is incomplete | Confirmed defect | Low | High | `README.md:328-350` omits `POST /screenings/{id}/cancel`, `DELETE /admin/sources/{code}`, `/me`, `/me/projects`, `/admin/users`, `/admin/executions`. | Maintainability, Usability | S | UX-026 |
| API-020 | Validation reports only the first invalid field | Recommendation | Low | High | `ScreeningInput.From` (`src/Radar.Api/Screening/ScreeningInput.cs:34-83`) throws via `CommonExceptions.InvalidField` at the first invalid field (for example … | Usability | S | — |
| API-021 | Action verb `/cancel` as a path segment | Recommendation | Low | High | `[HttpPost("{id:guid}/cancel")]` at `src/Radar.Api/Screening/ScreeningsController.cs:97`, `CancelAsync` returning the screening at lines 101-104; … | Maintainability | S | — |
| API-024 | PATCH semantics cannot distinguish `null` from absent | Potential risk | Low | Medium | PATCH DTOs declare plain `string?` properties (`src/Radar.Api/Admin/AdminContracts.cs:66,69,72,75`) and state "a field that does not come keeps its value, and an empty … | Compatibility, Usability | S | — |
| API-026 | Problem-details `type`/`instance` and client use of `code` unverified | Hypothesis | Low | Low | The portal reads only `detail` and `title` of an error body (`web/src/app/core/api/radar-api.ts:181-187`) … | Compatibility, Usability | S | — |
| ARCH-007 | README claims single-instance assumptions that the code seems not to need | Hypothesis | Low | Low | `README.md:707` vs `OutboxRelay` (`UPDLOCK, READPAST`), `WebhookDispatcher` (lease claim), `ScreeningLocks` (row locks) … | Reliability, Maintainability | S | — |
| ARCH-008 | Background services share the API process | Recommendation | Low | Medium | `src/Radar.Api/RadarApiConfiguration.cs:183-184` (`MaintenanceService`, `WebhookDispatcher`) and `:200-202` (`ApiTopicsInitializer`, `OutboxRelay`, … | Reliability, Maintainability | S | — |
| ARCH-010 | Duplicated classes and constants across hosts and languages | Recommendation | Low | High | `src/Radar.Api/Infrastructure/Evidences/EvidenceStorageOptions.cs:4` and `src/Radar.Execution/Evidences/EvidenceStorageOptions.cs:7`; … | Maintainability | S | — |
| ARCH-012 | Cancellation has no first-class state | Potential risk | Low | Medium | `src/Radar.Api/Screening/ScreeningCancellation.cs:65` (search gets `ErrorCode = SearchErrorCodes.Cancelled`; class summary at `:10`); … | Compatibility, Usability | S-M | — |
| ARCH-017 | Documentation and decision records are thin; mixed language | Recommendation | Low | Medium | only `docs/adr/0001-tenant-cliente-aplicaciones-canales.md` exists (file-level; the "~8 structural decisions" count is my own enumeration, see section 8); … | Maintainability | M | — |
| CODE-007 | Spanish identifiers in code | Confirmed defect | Low | High | Method `Constancia` at `AdverseMediaScraper.cs:468`, `SecopScraper.cs:113`, `SocrataScraper.cs:121` (the grep was limited to the first matches; more may exist); … | Maintainability | S | — |
| CODE-011 | `ConfigureAwait(false)` is used everywhere in application code | Recommendation | Low | High | About 199 occurrences in `src/Radar.Api` alone (`git grep -o`); no analyzer rule (CA2007) configures the policy | Maintainability | S | — |
| CODE-014 | Public API contracts depend on persistence-layer types | Recommendation | Low | High | `ScreeningContracts.cs:2` `using Radar.Api.Infrastructure.Persistence;` for `ScreeningStatus`, `SearchStatus`, `SubjectType`; … | Compatibility, Maintainability | S | — |
| CODE-015 | An Office lock file is committed | Confirmed defect | Low | High | `git ls-files docs` lists `docs/~$Radar-presentacion-corta.pptx` | Maintainability | S | — |
| CODE-016 | The one-type-per-file rule has a 28-file known-debt allow-list | Recommendation | Low | High | `tests/Radar.ArchitectureTests/Architecture/FileLayoutKnown.txt` (28 entries, including `ScreeningContracts.cs`, `ScreeningService.cs`, `AdminContracts.cs`) | Maintainability | M | — |
| CODE-017 | The Python `PJ` scraper is a stub for an inactive source | Recommendation | Low | High | `workers/python/radar_worker/sources/pj.py:11-16` always raises `SourceError`; the source is deactivated by `V20261203000000__deactivate_pj.sql:2`; … | Maintainability | S | — |
| PERF-010 | Constant database polling from hosted services | Potential risk | Low | Medium | `appsettings.json:22-68` (relay 1 s, webhooks 2 s, maintenance 30 s); … | — | S | — |
| PERF-011 | Static assets served without compression or cache headers | Recommendation | Low | High | `web/nginx.conf.template:1-30` (whole file: no `gzip` directive; the only `Cache-Control` is `no-store` at `:20`, none for hashed assets); … | — | S | — |
| PERF-012 | No HEALTHCHECK; restart policy, shm and stop grace not defined in repo | Recommendation | Low | High | `src/Radar.Api/Dockerfile:1-19`, `src/Radar.Worker/Dockerfile:1-23`, `web/Dockerfile:1-25` (whole files; grep for `HEALTHCHECK` returns no match); … | — | S | — |
| PERF-013 | Dockerfile build/cache inefficiencies and unpinned dev base | Recommendation | Low | High | `src/Radar.Api/Dockerfile:5-6` and `src/Radar.Worker/Dockerfile:4` (`COPY . .` precedes the restore/publish step ⇒ no restore layer cache); … | — | S | — |
| PERF-014 | Adverse Media searches are heavy and long-running (hypothesis) | Hypothesis | Low | Low | `src/Radar.Sources/AdverseMedia/AdverseMediaScraper.cs:75-106` (up to 60 articles full text, `maxPages` 4, 30 classification calls at concurrency 4, 6 min Foundry client … | — | S | — |
| PERF-017 | Python worker readiness gaps if deployed | Potential risk | Low | Medium | `workers/python/radar_worker/kafka_io.py:30-51` (`flush(30)` per publish, single shared producer), `:54-62` (`max.poll.interval` = budget + 120 s) … | — | M | — |
| PERF-018 | Admin listings load whole lookup tables per request | Potential risk | Low | Medium | `src/Radar.Api/Admin/ExecutionAdministration.cs:51-52` (all applications and tenants into dictionaries per page); `UserAdministration.cs:14` (unpaginated users) | — | S | — |
| SEC-012 | Chromium may run without sandbox on third-party sites | Potential risk | Low | Low | `src/Radar.Sources/Browser/PlaywrightBrowserProvider.cs:81-87` (launch args only `--disable-blink-features=AutomationControlled`; … | Security | S-M | — |
| SEC-013 | Portal nginx lacks security headers and rate limiting; `AllowedHosts=*` | Confirmed defect | Low | High | `web/nginx.conf.template:10-14` (`/api/` proxy; `:13` appends client XFF); … | Security | S | UX-022 |
| SEC-014 | Demo tenants and `radar-dev-local` seeded in every environment | Confirmed defect | Low | High | `src/Radar.Api/Resources/Db/Migration/V20261201000100__seed_catalog.sql:414-438` (application `radar-dev-local` linked to demo tenants; … | Security | S | — |
| SEC-016 | Python worker silently falls back to the Azurite development connection string | Confirmed defect | Low | High | `workers/python/radar_worker/settings.py:8-12,38-40` (well-known public Azurite key used when `RADAR_EVIDENCES_CONNECTION_STRING` is unset); … | Reliability, Security | S | — |
| SEC-017 | Base images pinned by tag, not digest | Recommendation | Low | High | Dockerfiles use `mcr.microsoft.com/dotnet/aspnet:10.0`, `python:3.12-slim`, nginx-unprivileged tag; `compose.yaml` `mssql/server:2022-latest`; … | Security | S | — |
| SEC-018 | Subject data sent to Azure AI Foundry: authorization/residency to confirm | Hypothesis | Low | Low | `src/Radar.Sources/Classification/FoundryRiskClassifier.cs:180-193` (subject `name`, `country`, `taxId` placed in the request) and `:196-` (article in the same input); … | Security | S | ARCH-013 |
| UX-006 | A new `Idempotency-Key` is generated per attempt, defeating retry protection | Potential risk | Low | Medium | `new-screening-page.ts:411` and `screening-detail-page.ts:153` call `crypto.randomUUID()` inside each submit; the key is not kept across retries. | Reliability, Efficiency | S | — |
| UX-009 | Dates use the default `en-US` locale and four different formats in a Spanish UI | Confirmed defect | Low | High | No `LOCALE_ID`/`registerLocaleData` (`app.config.ts:8-15`). Formats: `'dd/MM/yyyy, hh:mm a'` (`screenings-page.ts:71`, `executions-page.ts`, `sources-page.ts:121`) … | Usability | S | — |
| UX-012 | Ambiguous link text "Ver" for finding sources | Confirmed defect | Low | Medium | `screening-detail-page.html:217-219` (`<a [href]="f.url" target="_blank" …>Ver</a>`, new tab with no hint). | Usability | S | — |
| UX-015 | Business and presentation logic mixed; no data layer; client-side paging | Potential risk | Low | Medium | Pages call `RadarApi` directly and own filtering/sorting/paging of the whole source catalogue in memory (`web/src/app/pages/sources/sources-page.ts:511-540`: … | Maintainability, Efficiency | M | — |
| UX-018 | `@angular/cdk` is declared but unused | Confirmed defect | Low | High | `web/package.json:14`; lock `pnpm-lock.yaml:143` (22.3.0); grep `angular/cdk` in `web/src` → none. The shared context says the portal "usa `@angular/cdk`". | Maintainability, Security | S | — |
| UX-020 | Language handling: hard-coded Spanish, raw backend values and mixed naming in the UI | Potential risk | Low | Medium | Hard-coded Spanish strings in templates, e.g. `web/src/app/pages/sources/sources-page.ts:18`, `web/src/app/pages/screenings/screenings-page.ts:17`, … | Compatibility, Usability | M | — |
| UX-021 | Integration page: dead `/swagger` link and hand-maintained endpoint table | Confirmed defect | Low | Medium | `integration-page.ts:280` uses absolute `href="/swagger"` (ignores `<base href>` such as `/radar/`); … | Compatibility, Usability | S | — |
| UX-025 | First-load experience: redirect in app initializer and generic failure | Hypothesis | Low | Low | `auth.service.ts:22-52` awaits `loginRedirect` inside `provideAppInitializer` (`app.config.ts:11`); the `<app-root>` is empty until bootstrap completes; … | Usability | S | — |
| UX-028 | Active client is only visible in the sidebar | Hypothesis | Low | Low | Page headers say "tu cliente" without a name (`web/src/app/pages/screenings/screenings-page.ts:17`, `web/src/app/pages/new-screening/new-screening-page.ts:17`, … | Usability, Security | S | — |
| UX-029 | Typography: font not loaded, small px sizes | Confirmed defect | Low | Medium | `_tokens.scss:40` lists `'Inter'` first, but `index.html:1-13` and `angular.json` styles load no font (no `@font-face`, no link) → falls back to `Segoe UI`/system fonts; … | Usability | S | — |

### 6.4 Technical debt themes

| Theme | Main findings | Debt type |
| --- | --- | --- |
| Deployment posture | SEC-001, ARCH-001, SEC-009, PERF-012, PERF-006 | Configuration / operational |
| Missing safety net | CODE-002, CODE-003, API-012, UX-023 | Test debt |
| Contract and language consistency | API-013, API-007, CODE-006, API-014, API-025 | Design / documentation debt |
| Python worker governance | SEC-010, ARCH-004, SEC-016 | Process / supply-chain debt |
| Asynchronous pipeline robustness | ARCH-002, ARCH-003, ARCH-006, API-003, ARCH-011 | Design debt |
| Portal design system and accessibility | UX-002, UX-003, UX-008, UX-010, UX-019, UX-027 | UI debt |
| Capacity knowledge | PERF-002, PERF-003, PERF-004, PERF-008, PERF-015 | Unmeasured capacity |
| Knowledge for agent-first work | CODE-018, ARCH-017, ARCH-015 | Documentation debt |

---

## 7. Proposed architecture (TO-BE)

**Keep the current shape.** No microservices split, CQRS/event sourcing, DDD/hexagonal rewrite, new broker or new database: each adds RAM and operational cost on a shared 8 GB VM without evidence of need (`ARCH-report.md` §7). The target is a **hardened modular monolith** with independent, bounded changes:

```mermaid
flowchart LR
  subgraph TO-BE
    Portal2["Portal\n(CDK UI kit, a11y tested)"] --> Api2
    Api2["Radar.Api\nEntra-only in every deployed env\njobs individually switchable"] --> DB2[(SQL Server\nisolation tested in CI)]
    Api2 -- "relay with parking + metrics" --> K2{{Kafka + DLQ}}
    K2 --> W1["Worker image\nprofile Http"]
    K2 --> W2["Worker image\nprofile Browser\n(GC limit, shm)"]
    K2 --> W3["Python worker\nin CI/CD + scanned"]
    C[("contracts/\nOpenAPI + JSON Schemas\n+ golden samples")] -.-> Api2
    C -.-> W3
    C -.-> Portal2
    Api2 -- "webhook via SSRF-safe client" --> Ext["Consumer apps"]
  end
```

| Change | Why | Findings |
| --- | --- | --- |
| Entra-only authentication in every deployed environment, with a startup guard | Security AC1 | SEC-001 |
| Consumer-availability guard in the planner; Python worker in CI/CD or formally deferred | Reliability AC2 | ARCH-001, SEC-010 |
| Language-neutral `contracts/` folder (committed OpenAPI, JSON Schemas for webhooks and Kafka, golden samples) shared by C#, Python and TypeScript | Compatibility AC1/AC4 | API-012, API-013, API-007 |
| SSRF-safe outbound client shared by webhooks and sources | Security AC4 | SEC-002, SEC-003 |
| Outbox with bounded attempts and parking, publish outside the long transaction; staleness check in workers; Python DLQ | Reliability AC3 | ARCH-002, ARCH-003, ARCH-004 |
| Observability for the async pipeline (outbox age, consumer lag, expiries, webhook failures) | Reliability (supporting) | ARCH-011 |
| Worker profiles deployable as separate instances of the same image when measurement justifies it; explicit limits per container | Efficiency AC1/AC3 | PERF-002, PERF-008, ARCH-009 |
| Global concurrency limiter only if a source proves it needs one | Efficiency AC1 | ARCH-006 |
| Shared CDK-based UI kit for the portal | Usability AC3/AC4 | UX-002, UX-019, UX-027 |

---

## 8. Prioritized remediation roadmap

No dates are committed; durations are indicative effort windows. Each phase is independently shippable.

| Phase | Goal | Items (findings) | Effort |
| --- | --- | --- | --- |
| **P0 — Immediately** | Close the open door and the dead end | SEC-001 (Entra in QA or restrict network access now; startup guard); decision D-1 and then deactivate or deploy INTERPOL (ARCH-001); rotate and remove the credentials committed in a migration (SEC-004); remove the hotfix Trivy bypass (SEC-009) | S–M |
| **P1 — Quick wins (1–2 weeks)** | Remove exploitable chains and visible defects | SEC-002 SSRF-safe client; SEC-003 source settings; API-011 scope `/me/projects`; UX-001 evidence download; PERF-002 GC limit + shm; PERF-006 log rotation; PERF-012 healthchecks/restart policy; SEC-013 headers + PERF-011 compression; ARCH-015 mojibake fix with test; CODE-018 `AGENTS.md` / Copilot instructions | S each |
| **P2 — Foundations (2–6 weeks)** | Build the safety net before changing behaviour | CODE-003 Testcontainers integration suite in PR CI with no exclusion; CODE-002 orchestration unit tests; API-012 committed OpenAPI + breaking diff; API-013 shared schemas + C#↔Python contract tests; SEC-010 Python CI/CD, lock file, Dependabot pip, Trivy; security gates (CodeQL, SCA, secret scanning/gitleaks) from `SEC-report.md` §8; UX-002 CDK dialogs; UX-023 frontend a11y tests | M–L |
| **P3 — Robustness (1–2 months)** | Harden the async pipeline and consistency | ARCH-003/ARCH-004 outbox parking and Python DLQ; ARCH-002 staleness and cancellation; API-003 webhook retry policy; API-007 English contract text in one release; CODE-006 glossary and non-breaking renames with aliases; API-010/API-025 pagination; ARCH-011 metrics and alerts; SEC-007 audit trail once D-9 is decided; ADRs (ARCH §8) | M |
| **P4 — Capacity and experience (after baseline)** | Size and scale with evidence | PERF-015 baseline B0–B6 (authorised, QA only); PERF-003 consumer concurrency and partitions; PERF-004/005 memory and CPU shape; ARCH-006 global limits if needed; UX roadmap phases 2–3 (UI kit, responsive layout, findings-first results) after D-15 | M–L |

Dependencies: P2 integration tests precede P3 behavioural changes; contract schemas precede deploying the Python worker; the design-system decision (D-15) precedes the UI kit; the capacity baseline needs D-4 and written authorisation from the VM owner.

---

## 9. Architecture decisions requiring stakeholder approval

### 9.1 Decisions

| ID | Decision | Options | Recommendation | Blocks |
| --- | --- | --- | --- | --- |
| D-1 | Is INTERPOL (Python) required now? | Deploy Python worker via CD / deactivate Python sources until ready | Deactivate now; deploy after SEC-010 | ARCH-001, SEC-010 |
| D-2 | QA authentication until Entra registration exists | Restrict network access / create the Entra app registration now | Both: restrict immediately, register Entra | SEC-001 |
| D-3 | May applications sharing a tenant see each other's data? | Tenant-level isolation (today) / application-level isolation | Decide explicitly, then test | SEC-005, API-011 |
| D-4 | Capacity targets | N concurrent screenings or subjects per minute; p95 of `POST /screenings` and to `screening.completed` per profile | *[Pendiente]* | PERF baseline, Eff AC2 |
| D-5 | Contract format and location | OpenAPI + JSON Schema in `contracts/` / Avro + registry | OpenAPI + JSON Schema (no new infrastructure) | API-012, API-013 |
| D-6 | API language | English-only contract text with stable `code`s | English in one release | API-007, Compat AC4 |
| D-7 | Deprecation period for v1 routes after renames | *[Pendiente]* | — | Compat AC2 |
| D-8 | Foundry data flow | Approve with residency and contract / restrict / disable | Legal and data-protection approval first | SEC-018 |
| D-9 | Audit trail and retention | What is logged, retention and deletion of personal data and evidences | *[Pendiente]* | SEC-007, Sec AC6 |
| D-10 | Global vs per-process source concurrency | Keep per process / add a global limiter | Keep until a source proves the need | ARCH-006 |
| D-11 | Worker deployment units | One process for Http+Browser / separate instances per profile | Split only after measurement | PERF-002, ARCH-009 |
| D-12 | Python worker governance model | Same repository with full CI/CD / separate repository | Same repository, full CI/CD | SEC-010 |
| D-13 | Ordering requirements across searches | None / per subject / per screening | *[Pendiente]* | ARCH-003 |
| D-14 | Can the API run more than one instance? | Keep documented single instance / prove multi-instance with a test and update the README | Decide on the evidence of a two-instance integration test | ARCH-007, Eff AC3 |
| D-15 | Mandatory EY design system? | Adopt EY library / CDK-based in-house kit / Angular Material | Confirm mandate before UX phase 2 | UX-019 |
| D-16 | Idempotency-key retention and scope | *[Pendiente]* | — | API-016, UX-006 |

### 9.2 Values pending business definition *[Pendiente]*

- Deprecation period for incompatible contract changes (Compatibility AC2).
- Availability SLA, RTO and RPO (Reliability AC5).
- Confirmation of the 15-minute search deadline and acceptable screening latency (Reliability AC2).
- Capacity: N concurrent screenings or subjects per minute; p95 of `POST /screenings`; p95 to `screening.completed` per profile (Efficiency AC2).
- Minimum complexity and coverage thresholds (Maintainability AC6).
- Accessibility level (WCAG 2.2 AA proposed) and key-task success rate (Usability AC4).
- Closure SLA for weekly security scan findings (Security AC5).
- Retention and deletion of personal data and evidences; audit-trail content (Security AC6).
- Information classification and applicable regulation (Peru, Colombia).
- Expected volume, number of tenants and applications, horizon for stg/prod.
- Whether INTERPOL is needed now (D-1).
- Ordering requirements across searches (D-13).
- Rate limits accepted by each source provider.
- Legal approval for Azure AI Foundry processing (D-8).
- Whether applications sharing a tenant may see each other's data (D-3).
- Whether an EY corporate design system is mandatory and where it is documented (D-15).
- Alert thresholds for the asynchronous pipeline.
- Idempotency-key retention (D-16).

---

## 10. Testing and validation strategy

Principle: **prove the guarantees before changing them.** Integration tests are never excluded from CI; they run on the CI runner with Testcontainers.

| Layer | What | Tooling | Gate |
| --- | --- | --- | --- |
| Unit — orchestration | `SearchExecutor` (retry, timeout, budget), `SearchResultsIngestor` (duplicate, out-of-order, mismatch), expiry, cancellation, `OutboxRelay`, `WebhookDispatcher`, `SafeWebFetcher` | xUnit + `ManualTimeProvider` + fakes | PR, required |
| Architecture | Keep the 33 rules; add vocabulary (banned terms) and contract-parity rules | ArchUnitNET | PR, required |
| Integration | Tenant isolation on real SQL Server, DbUp migrations, idempotency, outbox → Kafka → ingestion round trip, evidence storage, Development-auth guard, `/me/projects` scoping, two-instance relay/maintenance (D-14) | `tests/Radar.IntegrationTests` with Testcontainers (MsSql, Kafka, Azurite) + `Mvc.Testing`; **remove** `Category!=Integration` from CI | PR, required |
| Contract | Committed OpenAPI with breaking-change diff; JSON Schema validation of webhook and Kafka messages from C# and Python with shared golden samples | OpenAPI diff tool, JsonSchema.Net, pytest | PR, required |
| Security | SSRF test matrix (private ranges, IPv6 forms, rebinding), HMAC verification with a reference receiver, CodeQL, SCA, secret scanning, Trivy on four images with no hotfix bypass | See `SEC-report.md` §8 | PR / release, blocking |
| Python | pytest, ruff, mypy, lock file, Dependabot pip | New CI job for `workers/python` | PR, required |
| Frontend | Component tests for the CDK kit and evidence download; automated accessibility checks; keyboard walkthroughs | Vitest + axe-based checks | PR |
| Performance | Baseline B0–B6 (idle, single screening per profile, ramp, soak, refresh, polling, failure injection); CI smoke on Testcontainers | `dotnet-counters`, k6 or equivalent (proposed, not installed) | Manual, authorised, QA only |
| Acceptance | Each finding's acceptance criteria become the definition of done of its remediation item | — | Review |

Coverage reporting should be published from `coverlet` immediately; the threshold stays *[Pendiente]* until the business defines it.

---

## 11. Annex — specialist deliverables

| Specialist | Report | Specific deliverables (section) |
| --- | --- | --- |
| Software Architect (ARCH) | [`ARCH-report.md`](ARCH-report.md) — 17 findings | AS-IS C4 and flows (§2), dependency analysis (§3), decision classification (§4), quality traceability (§6), TO-BE (§7), ADR candidates (§8), incremental plan (§9), *[Pendiente]* (§10), limitations (§11) |
| Code Quality (CODE) | [`CODE-report.md`](CODE-report.md) — 19 findings | Assessment, glossary and rename map, standards, lint/quality gates (§5), test gaps and refactoring priorities (§6), findings, limitations |
| API & Integration (API) | [`API-report.md`](API-report.md) — 26 findings | Endpoint inventory, mapping, REST standard, contract assessment, breaking-change analysis, webhook readiness, migration strategy (§8), quality assessment (§9), findings (§10), limitations |
| UX/UI (UX) | [`UX-report.md`](UX-report.md) — 29 findings | Frontend architecture, user journeys, components, design-system gaps, library matrix, findings, principles, roadmap (§8), runtime vs code (§9), summary (§10), limitations (§11) |
| Security (SEC) | [`SEC-report.md`](SEC-report.md) — 18 findings | Executive summary, threat model, findings, dependency and container inventory (§6), positive controls (§7), priorities, gates and weekly scan workflow (§8), *[Pendiente]* (§9) |
| Performance (PERF) | [`PERF-report.md`](PERF-report.md) — 19 findings | Runtime inventory, resource assessment (§2), budget proposal (§3), bottlenecks (§4), container recommendations (§5), baseline plan (§6), capacity risks (§7), roadmap (§8), findings, limitations |
| Coordinator | [`00-inventory.md`](00-inventory.md) | Shared inventory |

The PERF report uses an internal QA VM snapshot (not published); configuration values from that snapshot are intentionally withheld in all reports.

---

## Incremental modernization proposal

Modernize **in place, in small reversible steps**, each guarded by tests and gates that already fit the repository's conventions:

1. **Stabilise (P0–P1).** Make QA authenticate like production, stop dead-end searches, close SSRF and the `/me/projects` disclosure, deliver evidence download and set container memory/health basics. No architectural change.
2. **Prove (P2).** Add the integration, contract and orchestration tests; commit the OpenAPI contract and shared schemas; bring the Python worker under the same CI/CD and supply-chain controls; add `AGENTS.md` so humans and agents share the same rules. From here on, every behavioural change is verified in CI.
3. **Harden (P3).** Improve the outbox, staleness, webhook retries and observability; unify contract language and vocabulary with aliases and a deprecation window; record the decisions as ADRs.
4. **Scale with evidence (P4).** Run the authorised baseline, then split worker profiles, tune partitions or add a global limiter only where the numbers require it; evolve the portal onto a shared accessible component kit once the design-system mandate is known.

The architecture stays a modular monolith with Kafka-distributed workers. Each step is independently deployable, keeps v1 compatible, and is accepted by the acceptance criteria of the findings it closes. No change is implemented by this audit.
