# ARCH report — Software Architecture Audit of Integrity Radar

- Scope: repository at `main` (HEAD `20705f1`), read-only static review. Nothing was built, run or load-tested.
- Reference values (15-minute search timeout, 1536 MB worker limit) are treated as reference, not requirements. Any threshold not defined by the business is marked **[Pendiente]**.
- Secrets: none reproduced (the Azurite dev-key fallback in `workers/python/radar_worker/settings.py:8-12` is only referenced).

## 1. Executive summary

Radar is a **modular monolith API + Kafka-decoupled execution workers** over a single SQL Server database. The core design is sound: transactional outbox, idempotent result ingestion, lease-based webhook delivery, workers with no DB access, and acyclic project dependencies enforced by 33 ArchUnit rules. These are good decisions and should be preserved.

The risks are concentrated at the **edges of that design**, not in its shape:

1. An active Python-profile source (INTERPOL) has no deployed consumer (CD never builds the Python worker). Searches for it hang until expiry (ARCH-001).
2. Staleness and cancellation are not propagated to workers; expired searches are still executed (ARCH-002).
3. The outbox relay can be blocked by a single unpublishable message and holds a DB transaction during Kafka produce (ARCH-003).
4. The C#↔Python contract is duplicated by hand with no schema or contract tests (ARCH-005).
5. Integration tests for the critical concurrency paths do not exist (ARCH-016).

Recommendation: **no re-architecture**. Evolve incrementally (section 9). Microservices, CQRS, hexagonal or DDD rewrites are not justified by the evidence and would stress the 8 GB RAM budget.

Findings by severity: **High 1, Medium 9, Low 7, total 17** (see section 5).

## 2. Architecture AS-IS

### 2.1 Components (verified in code)

| Component | Role |
|---|---|
| `Radar.Api` (ASP.NET Core) | REST `/api/v1`, EF Core on SQL Server (schema `radar`, DbUp migrations at startup), tenant global query filters on 8 entities (`RadarDbContext.cs:183-258`). Hosts 4 background services (OutboxRelay, SearchResultsConsumer, MaintenanceService, WebhookDispatcher) + ApiTopicsInitializer. |
| `Radar.Worker` | Web host exposing only health probes; runs `Radar.Execution` consumers per profile (`Profiles` config). |
| `Radar.Execution` | `SearchRequestConsumer`, `SearchExecutor` (per-source semaphore, timeout, 2 attempts within a 270 s budget), evidence storage. |
| `Radar.Sources` | 40 catalog sources behind `ISourceScraper`. |
| `Radar.Contracts` | Messages, enums, evidence folder rules. |
| `workers/python` | Python worker for `execution_profile='Python'` sources (INTERPOL). Outside `Radar.slnx`. |
| `web/` (Angular) + nginx | Portal; nginx proxies `/api/` (`web/nginx.conf.template:10-24`). |
| Infra | SQL Server, Kafka (shared platform), Azure Blob (Azurite locally), optional Azure AI Foundry classifier. |

### 2.2 C4 context

```mermaid
---
title: "Radar - System Context"
---
flowchart TB
  op(["<b>Compliance analyst</b><br/>[Person]<br/>Uses portal"]):::person
  app["<b>Consumer apps (iHub AI, Integrity+, ...)</b><br/>[External system]<br/>Call REST API, receive webhooks"]:::ext
  radar["<b>Integrity Radar</b><br/>[System]<br/>Screening of subjects against public sources"]:::system
  src["<b>Public sources</b><br/>[External system]<br/>Sanctions lists, SUNAT, INTERPOL, news"]:::ext
  idp["<b>Entra ID</b><br/>[External system]<br/>SSO / bearer tokens"]:::ext
  kafka["<b>Kafka (platform)</b><br/>[External system]<br/>Message bus"]:::ext
  foundry["<b>Azure AI Foundry</b><br/>[External system]<br/>Optional risk classification"]:::ext
  op -- "Portal (HTTPS)" --> radar
  app -- "REST + webhook callbacks" --> radar
  radar -- "HTTP / headless browser" --> src
  radar -- "Token validation" --> idp
  radar -- "Publish / consume" --> kafka
  radar -- "Subject + article fragments<br/>[validate legality]" --> foundry
    classDef person fill:#08427b,stroke:#052e56,color:#ffffff
    classDef system fill:#1168bd,stroke:#0b4884,color:#ffffff
    classDef container fill:#2f6fb0,stroke:#1f4e7d,color:#ffffff
    classDef component fill:#cfe3f8,stroke:#2f6fb0,color:#0b2540
    classDef ext fill:#666666,stroke:#4d4d4d,color:#ffffff
    classDef proposal fill:#fff4d6,stroke:#b7791f,color:#3d2a00,stroke-dasharray:5 3
```

### 2.3 C4 container

```mermaid
flowchart LR
  subgraph Client
    Web[Angular portal + nginx]
    Ext[Consumer apps]
  end
  subgraph Radar
    Api["Radar.Api\nREST + EF Core\n(hosts OutboxRelay, ResultsConsumer,\nMaintenance, WebhookDispatcher)"]
    WkrH["Radar.Worker\nprofiles Http + Browser\n(Chromium)"]
    WkrP["Python worker\nprofile Python\n(NOT deployed by CD)"]
    DB[(SQL Server\nschema radar)]
    Blob[(Blob evidence)]
  end
  K{{"Kafka\nradar.search.requested.{profile}\nradar.search.completed / failed"}}
  Src[(Public sources)]
  Web -->|/api/v1| Api
  Ext -->|REST| Api
  Api --> DB
  Api -- outbox relay --> K
  K --> WkrH
  K -.-> WkrP
  WkrH --> K
  WkrP --> K
  K -- results --> Api
  WkrH --> Src
  WkrP --> Src
  WkrH --> Blob
  WkrP --> Blob
  Api -->|read| Blob
  Api -->|HMAC webhook| Ext
```

### 2.4 Screening flow

```mermaid
sequenceDiagram
  participant C as Client
  participant A as Api (ScreeningService)
  participant DB as SQL Server
  participant R as OutboxRelay
  participant K as Kafka
  participant W as Worker
  participant I as ResultsIngestor
  participant H as WebhookDispatcher
  C->>A: POST /screenings (Idempotency-Key)
  A->>DB: 1 tx: replay check, subject upsert, cache lookup, plan, screening+searches+outbox rows
  R->>DB: read outbox (UPDLOCK, READPAST)
  R->>K: produce requested.{profile} (inside DB tx)
  R->>DB: mark search Running, commit
  K->>W: consume (group radar-worker-{profile})
  W->>W: SearchExecutor (semaphore, timeout, 2 attempts / 270 s)
  W->>K: completed / failed, then commit offset
  K->>I: consume results
  I->>DB: 1 tx: lock screening row, ingest idempotently, try complete + enqueue webhook_deliveries
  H->>DB: lease-claim delivery
  H->>C: signed webhook (no redirects, backoff)
```

Lock ordering is documented and consistent: outbox rows → screening row → searches.

### 2.5 Architectural styles in use
Modular monolith (API) · event-driven work distribution (Kafka, profile-partitioned topics) · transactional outbox · competing consumers · shared-database multitenancy with logical isolation · plugin-style source catalog (scraper + migration row).

## 3. Dependency and responsibility analysis

| Project | Responsibility | Depends on | Notes |
|---|---|---|---|
| Radar.Contracts | Messages/enums/evidence folder rules | — | Leaf. Healthy. |
| Radar.Sources | Scrapers, matching, source SPI | Contracts | Cannot reference executor/hosts (ArchUnit). Cohesive. |
| Radar.Execution | Consumer, executor, evidence store | Sources (→Contracts) | No dependency on hosts. |
| Radar.Api | HTTP, persistence, outbox, ingest, webhooks, maintenance | Contracts only | Largest responsibility surface (see ARCH-008). |
| Radar.Worker | Host | Execution | Does not depend on Api. |
| workers/python | Python execution | none (hand-mirrored contract) | See ARCH-005, ARCH-014. |

- Circular dependencies: **none** (verified by project graph and `tests/Radar.ArchitectureTests/.../ProjectDependencyTests.cs`).
- Abstractions are proportional: `ISourceScraper`, `IEvidenceStore`/`IEvidenceReader`; no speculative layering found.
- Duplication across hosts: `EvidenceStorageOptions` (Api and Execution), `Partitions = 3` in both topic initializers, evidence-path logic in C# (`EvidenceFolders`/`EvidencePaths`) and Python (`evidence.py`) (ARCH-010).
- Catalog test `SourceCatalogTests.cs:47-52` asserts a Python source has no .NET scraper, but nothing asserts a consumer is deployed for it.

## 4. Decision classification

| Decision | Class | Rationale |
|---|---|---|
| Transactional outbox + idempotent ingest | Correct | Handles dual-write; ingestion ignores late/duplicate messages. Refinements in ARCH-003. |
| Webhook delivery table with lease | Correct | Multi-instance safe by construction. |
| Worker without DB access | Correct | Isolates scrapers; Kafka is the only channel. |
| Single SQL Server, `tenant_id` filters | Pragmatic | Fits 8 GB; isolation depends on filters and untested (ARCH-016). |
| Kafka as bus (shared platform) | Pragmatic | Already provided; no extra infra RAM. |
| Background jobs inside the API process | Pragmatic, pending validation | Cheap now; couples failure/scale with HTTP (ARCH-008). |
| Http + Browser profiles in one worker image/process | Pragmatic, pending validation | `Profiles` allows split but CD ships one component (ARCH-009). |
| Per-process concurrency limits | Pending validation | Multiplies on scale-out (ARCH-006). |
| Python source active without deployed consumer | **Incorrect (at risk)** | ARCH-001. |
| Outbox "break and retry forever" | **Incorrect (at risk)** | ARCH-003. |
| Expiry by `created_at`, no staleness check in worker | Needs revision | ARCH-002. |
| README "single API instance" assumption | Pending validation | Code looks multi-instance tolerant (ARCH-007). |
| Foundry classification with subject data | Pending validation (legal) | ARCH-013. |

## 5. Findings

Summary: High: ARCH-001 · Medium: ARCH-002, 003, 004, 005, 006, 009, 011, 015, 016 · Low: ARCH-007, 008, 010, 012, 013, 014, 017.

> Severity totals: **Critical 0 · High 1 · Medium 9 · Low 7 = 17**.

### ARCH-001 — Active Python-profile source (INTERPOL) has no deployed consumer
- **Type:** Potential risk
- **Severity:** High
- **Confidence:** Medium (QA runtime state not inspected; the worker may be run outside this repo's CD)
- **Evidence:** `src/Radar.Api/Resources/Db/Migration/V20261201000700__interpol_source.sql:10` (`execution_profile='Python'`, `is_active=1`); `.github/workflows/cd.yml:40-49` publishes only api, worker, web; `src/Radar.Api/Screening/SearchPlanner.cs` / `SourceSelection.cs` never check that a consumer exists; `README.md:75,648-650` (Python "second stage") vs `workers/python/README.md:15` ("works end to end"); `README.md:426` documents the equivalent trap for PJ.
- **Impact:** A search for the source stays Running until the 15-min expiry; the screening and its webhook are delayed and end `CompletedWithErrors`, for every screening that includes the source. Admin PATCH can activate any source (`SourceAdministration.UpdateAsync`), so the trap is reproducible.
- **Affected quality attributes:** Fiabilidad, Compatibilidad (webhook consumers), Usabilidad.
- **Recommendation:** Decide explicitly: (a) build/deploy the Python worker in CD, or (b) deactivate Python sources until it is deployed. Add a planner/catalog guard (e.g. a per-profile "consumer available" flag or heartbeat) so sources without a consumer are marked Skipped rather than waiting for expiry.
- **Estimated effort:** S (decision + deactivation) / M (CD + guard)
- **Acceptance criteria:** A screening that includes a Python source completes within the normal path in QA, or the source is reported Skipped immediately with a clear reason; a test fails if an active source's profile has no declared consumer.
- **Related findings:** ARCH-002, ARCH-014.

### ARCH-002 — Expiry is by `created_at`; stale requests are still executed; no cancel signal
- **Type:** Potential risk
- **Severity:** Medium
- **Confidence:** Medium
- **Evidence:** `src/Radar.Api/Screening/MaintenanceService.cs:63-66` (expires on `CreatedAt <= deadline`); `src/Radar.Execution/SearchExecutor.cs` never reads `SearchRequestedMessage.RequestedAt`; `src/Radar.Api/Screening/ScreeningCancellation.cs` only updates the DB; `OutboxRelay.MarkRunningAsync` sets Running at publish, not when a worker starts.
- **Impact:** Under load (e.g. a single Browser consumer queueing SUNAT searches) requests expire in the API but are still executed; results are discarded by the ingestor, the cache is not populated, evidence blobs are orphaned (known limit, `README.md:706`). Capacity is spent on useless work, which worsens the backlog.
- **Affected quality attributes:** Eficiencia, Fiabilidad.
- **Recommendation:** Make workers drop (and report) messages older than the search deadline **[Pendiente: business deadline]**; consider a distinct "queued" vs "running" state; document cancellation semantics in an ADR.
- **Estimated effort:** M
- **Acceptance criteria:** A message older than the deadline is not executed and produces a terminal outcome; no evidence is written for expired searches.
- **Related findings:** ARCH-006, ARCH-012.

### ARCH-003 — Outbox head-of-line blocking and Kafka produce inside a DB transaction
- **Type:** Potential risk
- **Severity:** Medium
- **Confidence:** High on the code behaviour; Medium on production likelihood
- **Evidence:** `src/Radar.Api/Infrastructure/Messaging/OutboxRelay.cs:75-127` (produce within the open transaction holding `UPDLOCK`), `:100-111` (`KafkaException` → `break`, retries the same row forever; `Attempts` only counted); `PublishTimeoutSeconds` clamps 5-300 s.
- **Impact:** One unpublishable message (e.g. oversize, serialization, topic issue) blocks all later searches for every tenant. A Kafka brownout holds locks and a DB connection up to the publish timeout.
- **Affected quality attributes:** Fiabilidad, Eficiencia.
- **Recommendation:** Add a max-attempts / parked state with an alert for poison rows, and skip rather than stall; evaluate publishing outside the DB transaction with a lease marker (standard outbox pattern). Keep ordering only where required **[Pendiente: confirm ordering is not needed across searches]**.
- **Estimated effort:** M
- **Acceptance criteria:** An integration test with a failing message shows later messages still publish and the poison row is parked and visible.
- **Related findings:** ARCH-004, ARCH-016.

### ARCH-004 — Poison-message handling is inconsistent and unbounded in the Python worker
- **Type:** Potential risk
- **Severity:** Medium
- **Confidence:** Medium
- **Evidence:** `workers/python/radar_worker/kafka_io.py:81-88` (on result-publish failure, seek back and retry forever, no cap/DLQ); malformed messages are committed and dropped, whereas the C# side uses the chassis dead-letter.
- **Impact:** A persistent publish error stalls the partition; malformed input is silently lost.
- **Affected quality attributes:** Fiabilidad.
- **Recommendation:** Bounded retries then dead-letter; align with the C# behaviour; log/metric dropped messages.
- **Estimated effort:** S
- **Acceptance criteria:** A test covers poison and unpublishable cases, ending in a DLQ record and an advanced offset.
- **Related findings:** ARCH-003, ARCH-014.

### ARCH-005 — C#↔Python message contract and matching logic duplicated by hand
- **Type:** Potential risk
- **Severity:** Medium
- **Confidence:** High
- **Evidence:** `workers/python/radar_worker/contracts.py`, `matching.py` mirror `Radar.Contracts` and `NameSimilarity`/`NormalizedName`; `README.md:823` lists JSON schemas in `contracts/` as pending; only an integer `SchemaVersion` check on the C# side.
- **Impact:** Silent drift changes matching scores or findings, or breaks deserialization, with no test to detect it.
- **Affected quality attributes:** Compatibilidad, Mantenibilidad, Fiabilidad.
- **Recommendation:** Publish a language-neutral schema (JSON Schema is the lowest-friction option; Avro/Schema Registry only if the platform already offers it — ADR) and add contract tests on both sides using shared golden samples, including matching vectors.
- **Estimated effort:** M
- **Acceptance criteria:** CI fails when either side changes the schema or the matching vectors diverge.
- **Related findings:** ARCH-010, ARCH-014.

### ARCH-006 — `maxConcurrency` is per process, not global
- **Type:** Potential risk
- **Severity:** Medium
- **Confidence:** High on code; Low on whether sources enforce limits **[Pendiente]**
- **Evidence:** `src/Radar.Execution/SearchExecutor.cs:23` (`_limits`) and `:39` (`SemaphoreSlim` created from the first request's `MaxConcurrency`); `workers/python/radar_worker/executor.py:33` (`_limits`) and `:83-87` (`_limit_for`).
- **Impact:** Scaling workers out multiplies load on an external source (risk of blocking/throttling); a catalog change applies only after restart.
- **Affected quality attributes:** Fiabilidad, Eficiencia.
- **Recommendation:** Decide if a global limit is needed (partitioning by source, or a distributed limiter) and document the single-process assumption until then.
- **Estimated effort:** M
- **Acceptance criteria:** ADR recorded; chosen mechanism verified with 2 worker replicas.
- **Related findings:** ARCH-009.

### ARCH-007 — README claims single-instance assumptions that the code seems not to need
- **Type:** Hypothesis
- **Severity:** Low
- **Confidence:** Low
- **Evidence:** `README.md:707` vs `OutboxRelay` (`UPDLOCK, READPAST`), `WebhookDispatcher` (lease claim), `ScreeningLocks` (row locks), `MaintenanceService` (idempotent, no leader election).
- **Impact:** Either the README is stale or an unseen hazard exists; blocks horizontal scaling decisions.
- **Affected quality attributes:** Fiabilidad, Mantenibilidad.
- **Recommendation:** Verify with a two-instance integration test; update README or code accordingly.
- **Estimated effort:** S
- **Acceptance criteria:** Test with two API instances shows no duplicate publishes or webhooks.
- **Related findings:** ARCH-008, ARCH-016.

### ARCH-008 — Background services share the API process
- **Type:** Recommendation (decision pending)
- **Severity:** Low
- **Confidence:** Medium
- **Evidence:** `src/Radar.Api/RadarApiConfiguration.cs:183-184` (`MaintenanceService`, `WebhookDispatcher`) and `:200-202` (`ApiTopicsInitializer`, `OutboxRelay`, `SearchResultsConsumer`).
- **Impact:** Relay, consumer, maintenance and webhooks fail and scale together with HTTP traffic. On an 8 GB shared VM a split is not obviously justified.
- **Affected quality attributes:** Fiabilidad, Mantenibilidad.
- **Recommendation:** Keep, but record an ADR and make the services individually switchable by configuration so a split is possible without code change.
- **Estimated effort:** S
- **Acceptance criteria:** ADR exists; per-service enable flags documented.
- **Related findings:** ARCH-007.

### ARCH-009 — Http and Browser profiles run in one worker process/image
- **Type:** Potential risk (decision pending)
- **Severity:** Medium
- **Confidence:** Medium (memory unmeasured)
- **Evidence:** `src/Radar.Worker/Dockerfile:18-20` (Chromium with `--with-deps`); `WorkerOptions.cs` 3 Http loops + 1 Browser; in-memory sanctions lists (`CachedValue<SanctionsList>`, 6 h TTL, per scraper); `cd.yml` ships a single `worker` component; 1536 MB reference limit.
- **Impact:** A browser memory spike can take down HTTP searches; memory budget under the 8 GB VM is unmeasured.
- **Affected quality attributes:** Eficiencia, Fiabilidad.
- **Recommendation:** Measure first (peak RSS with all lists loaded + Chromium). If tight, deploy two instances of the same image with different `Profiles` (no code change).
- **Estimated effort:** S (measure) / S-M (deploy split)
- **Acceptance criteria:** Measured peak memory documented; decision recorded.
- **Related findings:** ARCH-006.

### ARCH-010 — Duplicated classes and constants across hosts and languages
- **Type:** Recommendation
- **Severity:** Low
- **Confidence:** High
- **Evidence:** `src/Radar.Api/Infrastructure/Evidences/EvidenceStorageOptions.cs:4` and `src/Radar.Execution/Evidences/EvidenceStorageOptions.cs:7`; `const int Partitions = 3` at `src/Radar.Api/Infrastructure/Messaging/ApiTopicsInitializer.cs:13` and `src/Radar.Execution/Messaging/WorkerTopicsInitializer.cs:20`; evidence folder rule in `src/Radar.Contracts/EvidenceFolders.cs:12` vs `workers/python/radar_worker/evidence.py:21-27`; `KafkaTopicOptions` built with only name, partitions and replication factor (`ApiTopicsInitializer.cs:19`, `WorkerTopicsInitializer.cs:26`), so no DLQ or retention is defined there.
- **Impact:** Divergence risk, especially for evidence paths read by the API.
- **Affected quality attributes:** Mantenibilidad.
- **Recommendation:** Move shared options/constants to `Radar.Contracts`; cover evidence path with the contract tests of ARCH-005.
- **Estimated effort:** S
- **Acceptance criteria:** One definition per concept; golden test for the path.
- **Related findings:** ARCH-005.

### ARCH-011 — Observability gaps for the asynchronous pipeline
- **Type:** Potential risk
- **Severity:** Medium
- **Confidence:** Low
- **Evidence:** Positive: trace context is propagated by the API outbox (`src/Radar.Api/Infrastructure/Messaging/OutboxRelay.cs:169-175`, `src/Radar.Api/Screening/ScreeningService.cs:103`) and by the .NET worker (`src/Radar.Execution/Messaging/KafkaSearchResultPublisher.cs:44-50`). Gaps are absences and cannot be anchored to a single line: `workers/python/radar_worker/kafka_io.py` (1-97) and `workers/python/radar_worker/main.py` (1-38) contain no health endpoint, trace propagation or metrics, and no queue-depth/lag, unpublished-outbox age or expired-search signal was found in the files reviewed. Because the gaps rest on absence, Confidence is lowered to Low.
- **Impact:** The failure modes of ARCH-001/002/003 would go unnoticed until users complain. (Supporting attribute only.)
- **Affected quality attributes:** Fiabilidad (supporting: observability).
- **Recommendation:** Add outbox-age, expired-searches and consumer-lag metrics/alerts; trace context and health in the Python worker. Alert thresholds: **[Pendiente]**.
- **Estimated effort:** M
- **Acceptance criteria:** Dashboard/alert for the three signals; traces span API→worker→API.
- **Related findings:** ARCH-001, ARCH-002, ARCH-003.

### ARCH-012 — Cancellation has no first-class state
- **Type:** Potential risk
- **Severity:** Low
- **Confidence:** Medium
- **Evidence:** `src/Radar.Api/Screening/ScreeningCancellation.cs:65` (search gets `ErrorCode = SearchErrorCodes.Cancelled`; class summary at `:10`); `src/Radar.Api/Screening/ScreeningCompletion.cs:33` and `:98` (`FinalStatus`): cancelled searches become `Failed/Cancelled`, so the screening ends `CompletedWithErrors`; `src/Radar.Api/Screening/ScreeningsController.cs:92` documents the same behaviour.
- **Impact:** Consumers cannot distinguish a cancel from a failure; workers are not interrupted.
- **Affected quality attributes:** Compatibilidad, Usabilidad.
- **Recommendation:** Decide on a `Cancelled` terminal state in the API contract (versioned change) as part of the ADR on timeout/cancellation.
- **Estimated effort:** S-M
- **Acceptance criteria:** Contract and tests reflect the chosen semantics.
- **Related findings:** ARCH-002.

### ARCH-013 — Data sent to Azure AI Foundry needs a validated policy
- **Type:** Hypothesis (pending validation; overlaps SEC)
- **Severity:** Low
- **Confidence:** Low
- **Evidence:** `FoundryRiskClassifier.BuildInput` (`:176-209`) sends subject name, country, tax id and article fragments; enabled only when an endpoint is configured.
- **Impact:** Legal/authorization status of the transfer is unknown.
- **Affected quality attributes:** Seguridad.
- **Recommendation:** Record an ADR/data-flow decision with the owner; cross-reference the SEC audit. **[Pendiente]**
- **Estimated effort:** S
- **Acceptance criteria:** Approved policy documented; feature remains disabled until then.
- **Related findings:** none.

### ARCH-014 — Python worker is outside the solution, CI and CD
- **Type:** Potential risk
- **Severity:** Low (Medium if INTERPOL is required)
- **Confidence:** Medium
- **Evidence:** not in `Radar.slnx`; no pip ecosystem in Dependabot; dependencies have lower bounds only; 7 tests in `workers/python/tests/test_worker.py`; `cd.yml:40-49`.
- **Impact:** Unbuilt, unscanned and unpinned code; supply-chain and reproducibility gaps.
- **Affected quality attributes:** Mantenibilidad, Seguridad.
- **Recommendation:** Add the worker to CI (tests, image scan), pin dependencies, add pip to Dependabot; decide deployment per ARCH-001. Dockerfile OS-upgrade convention used in the other images should be applied.
- **Estimated effort:** M
- **Acceptance criteria:** CI runs Python tests and builds the image; pinned requirements.
- **Related findings:** ARCH-001, ARCH-005.

### ARCH-015 — Source-name encoding corruption (mojibake)
- **Type:** Confirmed defect
- **Severity:** Medium (visible to users/consumers; low technical risk)
- **Confidence:** High
- **Evidence:** `src/Radar.Sources/ServiceCollectionExtensions.cs:90-91` Contraloría names appear as `"ContralorÃ­a â€“ Sanciones Ley 29622"` (double-encoding + BOM). Catalog tests do not check names.
- **Impact:** Corrupted names in `source` payloads/portal; may be persisted if used as keys or labels.
- **Affected quality attributes:** Usabilidad, Compatibilidad.
- **Recommendation:** Re-save the file as UTF-8 and fix the literals; add a test rejecting non-ASCII mojibake patterns in names.
- **Estimated effort:** S
- **Acceptance criteria:** Names render correctly; test guards against regressions.
- **Related findings:** ARCH-017.

### ARCH-016 — No integration tests for the critical architectural paths
- **Type:** Confirmed defect (gap)
- **Severity:** Medium
- **Confidence:** High
- **Evidence:** `src/Radar.Api/Radar.Api.csproj:34` declares `InternalsVisibleTo Radar.IntegrationTests` but no such project exists; CI filter `Category!=Integration` matches nothing.
- **Impact:** Outbox, locking order, idempotency races, tenant filters and Kafka flows are unverified against real SQL Server/Kafka; ARCH-003 and ARCH-007 cannot be validated.
- **Affected quality attributes:** Fiabilidad, Seguridad (tenant isolation), Mantenibilidad.
- **Recommendation:** Create the integration suite with Testcontainers (SQL Server + Kafka) and run it in CI; do not exclude it by category.
- **Estimated effort:** L
- **Acceptance criteria:** CI executes tests for outbox, concurrent idempotent create, tenant isolation, ingest duplicates.
- **Related findings:** ARCH-003, ARCH-007.

### ARCH-017 — Documentation and decision records are thin; mixed language
- **Type:** Recommendation
- **Severity:** Low
- **Confidence:** Medium
- **Evidence:** only `docs/adr/0001-tenant-cliente-aplicaciones-canales.md` exists (file-level; the "~8 structural decisions" count is my own enumeration, see section 8); Spanish text beside English identifiers, e.g. `src/Radar.Api/Screening/ScreeningsController.cs:92` (Spanish XML doc), `src/Radar.Sources/Sanctions/ContraloriaScraper.cs:35` (Spanish error message), route `api/v{version}/screenings` at `ScreeningsController.cs:14`; demo seed data `src/Radar.Api/Resources/Db/Migration/V20261201000100__seed_catalog.sql:414-417` (tenants `demo-a`/`demo-b`) and `:431-437` (applications), which are regular migrations and therefore run in every environment. The absence of an agent/contributor instruction file and the "QA runs as `Development`" lead (from the coordinator inventory) cannot be anchored to a line here; Confidence is Medium overall and Low for those parts.
- **Impact:** Decision rationale is not discoverable; onboarding cost.
- **Affected quality attributes:** Mantenibilidad.
- **Recommendation:** Write the ADRs in section 8 (brief, one page each).
- **Estimated effort:** M
- **Acceptance criteria:** ADRs merged and linked from the README.
- **Related findings:** all.

## 6. Quality-attribute traceability matrix

| Attribute | Supporting design | Weakness (finding) |
|---|---|---|
| Compatibilidad | Versioned REST, HMAC webhooks, contracts project | ARCH-005, 012, 015 |
| Fiabilidad | Outbox, idempotent ingest, lease webhooks, retries | ARCH-001, 002, 003, 004, 006, 009, 011, 016 |
| Mantenibilidad | Acyclic projects + ArchUnit, scraper SPI, DbUp | ARCH-005, 010, 014, 016, 017 |
| Eficiencia | Cache per subject, per-profile workers | ARCH-002, 006, 009 (memory unmeasured) |
| Usabilidad | Async API with webhooks | ARCH-001, 012, 015 |
| Seguridad | Tenant filters, worker without DB access, no-redirect webhooks | ARCH-013, 014, 016 (details belong to SEC) |

## 7. Architecture TO-BE (evolutionary, not prescriptive)

Keep the current shape. Target changes are bounded and independent:

1. Consumer-availability guard so the planner only emits searches that can be served (ARCH-001).
2. Outbox with bounded attempts/parking and publish outside the long transaction (ARCH-003); staleness check in workers (ARCH-002).
3. Language-neutral contract with contract tests (ARCH-005); Python worker in CI/CD or formally deferred.
4. Hosted services individually switchable; worker profiles deployable as separate instances of the same image when measurement justifies it (ARCH-008/009).
5. Global-concurrency mechanism only if a source demonstrably requires it (ARCH-006).

Explicit non-recommendations: microservices split, CQRS/event sourcing, a hexagonal/DDD rewrite, or a new broker/DB. Each adds RAM and operational cost on an 8 GB VM with no evidence of need.

```mermaid
flowchart LR
  subgraph TO-BE
    Api2["Api (jobs switchable)"] --> DB2[(SQL Server)]
    Api2 -- relay w/ parking --> K2{{Kafka + DLQ}}
    K2 --> W1["Worker image\nprofile Http"]
    K2 --> W2["Worker image\nprofile Browser"]
    K2 --> W3["Python worker\n(in CI/CD)"]
    C[("contracts/ JSON Schema\n+ golden samples")] -.-> Api2
    C -.-> W3
  end
```

## 8. ADR candidates

1. Kafka + transactional outbox, ordering and poison handling.
2. Single shared DB with logical tenant isolation.
3. Profile-based worker split and deployment units.
4. API-hosted background services.
5. Cross-language contract strategy (JSON Schema vs Avro).
6. Search deadline, staleness and cancellation semantics.
7. Concurrency limiting (per-process vs global).
8. Evidence retention and orphan cleanup.
9. Python worker deployment model.
10. Policy for sending data to Azure AI Foundry.

## 9. Incremental improvements (ordered)

| Step | Effort | Findings |
|---|---|---|
| 1. Deactivate or deploy Python sources; add consumer guard | S-M | 001 |
| 2. Fix mojibake; add test | S | 015 |
| 3. Testcontainers integration suite (outbox, tenant, concurrency) | L | 016, 003, 007 |
| 4. Outbox parking + Python DLQ | M | 003, 004 |
| 5. Staleness check + cancellation decision | M | 002, 012 |
| 6. Contract schemas + contract tests; dedupe constants | M | 005, 010 |
| 7. Metrics/alerts for outbox age, lag, expiries | M | 011 |
| 8. Measure worker memory; decide split/global limits | S-M | 006, 009 |
| 9. Python CI/Dependabot/pinning | M | 014 |
| 10. ADRs | M | 017, 008, 013 |

## 10. Pending items for stakeholders [Pendiente]
- Business deadline per search and acceptable screening latency.
- Whether INTERPOL (Python) is required in QA/production now.
- Ordering requirements across searches.
- Source rate-limit constraints per provider.
- Legal approval for Foundry data flow.
- Alert thresholds and capacity targets.

## 11. Areas not inspected and limitations
- Scraper internals beyond `SanctionsListScraper`, `AdverseMediaScraper` and the Playwright provider.
- Angular component internals (only nginx/API wiring and auth presence checked).
- The chassis package (external `ey-org`): `KafkaConsumerLoop` retry, DLQ and commit semantics are unverified.
- Reusable workflows (`fv-repository-workflow`, `fv-platform-iac`) and the QA VM runtime; actual QA deployment state of Python worker.
- The `.pptx` document; `ScreeningQueries` and Admin services in detail; most migrations beyond the first, INTERPOL and PJ scripts.
- Nothing was built or executed; no load test. All capacity, memory and latency statements are unmeasured.
- Security and performance details are only cross-referenced and belong to the SEC/PERF audits.
