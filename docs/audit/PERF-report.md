# PERF — Performance & Infrastructure Audit (Integrity Radar)

Scope: repository `ey-org/fv-integrity-ai-radar-service`, branch `main` (HEAD `20705f1`). Read-only static audit plus an internal QA VM snapshot (not published; config values deliberately not reproduced).

## 0. Method and legend

- **[Observed]**: read directly from code, config, or the VM snapshot.
- **[Estimate]**: static reasoning, not measured. Every number marked as an estimate or proposal must be validated by the baseline plan (section 6).
- **Nothing was measured.** No load was generated, no container was inspected live, no `docker stats` or `sar` data was available. The snapshot predates the Radar containers: none of the 12 containers on the VM belong to Radar [Observed].
- Business-defined capacity targets, SLAs and volumes do not exist in the inputs: shown as *[Pendiente]*. No threshold in this report is a business requirement.
- No new databases, brokers or caches are recommended. Every recommendation reuses existing components (cost: configuration and measurement effort only).

## 1. Infrastructure and workload inventory

### 1.1 Host (QA VM, snapshot) [Observed]

| Item | Value |
|---|---|
| OS / RAM / swap | Linux, 7.7 GiB, **no swap** |
| Memory at snapshot (without Radar) | **available 4.5 GiB** |
| Disk | 29 GB, 16 GB free |
| Docker log/image settings | Log rotation and image housekeeping need review (internal QA VM snapshot (not published), values withheld) |
| Neighbours | 12 containers share the VM. Memory/CPU limits and restart policies of neighbours: **unknown** (internal QA VM snapshot (not published), values withheld) |
| Reverse proxy | Host reverse proxy compression/caching settings need review (internal QA VM snapshot (not published), values withheld) |
| Metrics history | Historical host metrics may exist (access not authorized/used) |

### 1.2 Radar workload [Observed]

| Component | Process model | Notes |
|---|---|---|
| `api` (.NET 10) | ASP.NET + 5 hosted services: `MaintenanceService` (30 s), `WebhookDispatcher` (2 s), `OutboxRelay` (1 s, batch 50), `SearchResultsConsumer` (2 loops: completed/failed), `ApiTopicsInitializer` (`RadarApiConfiguration.cs:183-202`, `appsettings.json:22-68`) | Migrates DB on startup (`Program.cs:17-25`). SQL: `EnableRetryOnFailure`, no pooling config |
| `worker` (.NET 10 + Playwright Chromium) | Http profile: 3 consumer loops; Browser profile: 1 loop; one Chromium per process (`WorkerOptions.cs:37-40`, `appsettings.json:23-49`) | `MaxProcessingSeconds` 270, `MaxAttempts` 2. Only documented limit: `MEMORY_LIMIT_WORKER=1536m` (`README.md:792`) |
| `web` (nginx-unprivileged + Angular SPA) | Static + `/api/` proxy (read timeout 120 s) | Lazy-loaded routes, budgets 650/700 kB initial |
| `python worker` | Dockerfile exists, **not built nor deployed** (`cd.yml:40-49`) | See PERF-001 |
| Kafka | Shared QA broker (topology per internal snapshot, values withheld); Radar adds request topics per profile (http, browser, python) plus completed/failed, **3 partitions each** (`WorkerTopicsInitializer.cs:20`) | |
| SQL Server | Tier and sizing **unknown** (external). Dev compose uses unpinned `mssql/server:2022-latest` | |
| Blob storage | Evidences (PNG etc.); API streams reads, worker uploads from memory | |

Catalog: ~37 Http sources + 1 Browser (SUNAT) + 1 Python (INTERPOL, active) [Observed from inventory and seeds]. A screening fans out to up to ~40 searches (one outbox row each).

### 1.3 Delivery pipeline [Observed]
`cd.yml`: publish matrix api/worker/web; `deploy-qa` with `max-parallel: 1` because parallel pulls previously broke layer extraction on the VM (symptom of VM I/O/storage fragility). Trivy blocking scan. The deploy implementation (`fv-repository-workflow` `azure-vm-deploy.yml`) is external: restart policy, `--shm-size`, healthcheck wiring and limits of api/web are unknown.

## 2. Resource consumption assessment

All figures are **[Estimate]** unless stated.

| Consumer | Driver | Assessment |
|---|---|---|
| Worker .NET heap | Sanctions lists cached in-process per scraper (`CachedValue<T>`, `listCacheHours` default 6), full `SanctionsEntry` objects + pre-normalized names; whole-body downloads as `string`/`byte[]` (UTF-16 ⇒ ~2× download, LOH) | Plausibly tens to a few hundred MB resident; refresh peaks higher (old + new copy). Unmeasured |
| Worker Chromium | One browser per process, SUNAT only; full-page PNG kept in memory; Playwright started with default flags | Lives outside the GC heap but inside the same 1536m cgroup; `/dev/shm` default 64 MB unless set externally |
| Worker CPU | Linear fuzzy scan over all entries of each list per search (`SanctionsScreener.Screen`, `NameSimilarity.MayMatch` prefilter); JSON/XML/CSV parsing on refresh; Adverse Media text processing | CPU-bound bursts; cores per container unknown |
| API memory | EF Core + JSON; `GetResultsAsync` loads all results incl. `NVARCHAR(MAX)` payloads | Typically 150–300 MB; peaks on large screenings. Unbounded (no limit documented) |
| API → SQL | Constant polling: relay 1 s, webhooks 2 s, maintenance 30 s; portal polls detail every 3 s while in progress | Light per call (filtered indexes exist) but constant; cost depends on SQL tier (unknown) |
| web | nginx static | ~10–30 MB; bundle ~612 KB raw main chunk (local `web/dist`, may be stale), uncompressed on the wire (PERF-011) |
| Disk | Container logs possibly unbounded (to verify), large Chromium layer | 16 GB free; real risk is log growth + image churn |
| Network | Sanctions lists (OFAC, UN, EU, UK, BIS, CSL ×9, etc.) re-downloaded every ≤6 h per worker instance | Moderate; scale-out multiplies it |

## 3. Memory and CPU budget proposal (Resource Budgeting)

Resource Budgeting = every container gets an explicit, measured memory and CPU request/limit, and the sum of limits (plus neighbours) must fit the host with headroom for page cache and spikes. Today only the worker has a documented limit.

**All values below are proposals, to be validated with the baseline (section 6); none is measured.**

| Container | Proposed memory limit | Proposed CPU | Rationale / adjust by |
|---|---|---|---|
| worker | keep **1536m** until measured; set `DOTNET_GCHeapHardLimitPercent` ≈ 50–60 (or `GCHeapHardLimit` ≈ 700–800 MB) so Chromium + native keep ≥ 600 MB | 1.5–2 vCPU (share) | Replace default 75% heap cap that can consume most of the cgroup. Tune after peak RSS measurement |
| api | 512m (starting point; set at 1.5–2× measured p95 RSS) | 1 vCPU | Currently unbounded; protects neighbours |
| web | 64m | 0.25 vCPU | nginx static |
| Shared Kafka broker share | owned by the platform team; **confirm limit and heap flags** | n/a | Shared broker (internal QA VM snapshot (not published), values withheld) |
| Radar total (limits) | ≈ 2.1 GiB | | Leaves ≈ 2.4 GiB of the 4.5 GiB available for neighbours' growth, page cache, kernel. No swap ⇒ no safety net |

Rule: sum(limits of all containers on the VM) must be reviewed against 7.7 GiB; a single un-limited neighbour can still starve Radar. Capacity targets (searches/min, concurrent screenings, tenants) are *[Pendiente]*.

## 4. Performance bottlenecks with evidence

1. **Dead-end Python route**: INTERPOL screenings only finish via expiry (≥ 15 min) — PERF-001.
2. **Worker concurrency model**: sequential loops, 3 Http consumers per worker, scale cap 3 per group by partitions; per-source semaphore waited inside the loop — PERF-003.
3. **Memory shape of worker**: whole-body downloads, in-memory lists, Chromium in same cgroup — PERF-002, PERF-004.
4. **CPU per search**: linear fuzzy scan — PERF-005.
5. **Result retrieval**: unpaginated results + 3 s polling doing ≥ 6 queries per detail call — PERF-007.
6. **Outbox/webhook sequential I/O** — PERF-009, PERF-019.
7. **Static delivery** without compression/caching — PERF-011.

## 5. Container configuration recommendations

- **Limits**: explicit `--memory`/`--cpus` for api, worker, web (section 3). Document them in README next to `MEMORY_LIMIT_WORKER`.
- **Worker `/dev/shm`**: `--shm-size=512m` (or launch Chromium with `--disable-dev-shm-usage`, which `PlaywrightBrowserProvider.cs:81-87` does not set). Alternatively `--ipc=host` is not recommended.
- **GC**: set `DOTNET_GCHeapHardLimitPercent` for worker; consider `DOTNET_GCConserveMemory` and keep workstation GC (confirm the GC mode in the deploy configuration). Do not enable Server GC in 1.5 GB.
- **Healthchecks**: add `HEALTHCHECK` (API `/health/live`, `/health/ready` already exist; web `GET /`; worker: a lightweight file/port or process-level check). Currently none in the three Dockerfiles.
- **Restart policy**: `unless-stopped` (or `on-failure`) on all three; verify in the external deploy workflow.
- **Stop grace**: `--stop-timeout` ≥ 330 s for worker (in-flight search up to 270 s) or accept redelivery (executor rethrows only on shutdown, message is re-read); document the choice.
- **Logs**: configure Docker log rotation (max size and max files) at the VM level; owner is the VM/IaC team. Verify the current setting first.
- **Images**: reorder Dockerfiles to copy `*.csproj` + restore before `COPY . .` (build-time only); pin `mssql/server` tag in `compose.yaml`; keep `apt/apk upgrade` in final stages (Trivy gate requires it). Periodic `docker image prune` on the VM.
- **nginx (web)**: enable `gzip` (JS/CSS/JSON/SVG), `Cache-Control: public, max-age=31536000, immutable` for hashed assets, `no-cache` for `index.html`/`config.json`. Host reverse proxy compression/caching settings need review (internal QA VM snapshot (not published), values withheld).

## 6. Baseline and benchmarking plan (reproducible, QA only, requires authorization)

Preconditions: written authorization from the QA/VM owner; Radar containers deployed with limits; test data = fictitious subjects only; no production data; no external traffic beyond the sources already configured in QA (use a reduced source selection or mocks so source providers are not hammered). Run outside peak QA hours of the other services on the VM.

| Step | What | Metric |
|---|---|---|
| B0 Idle | 30 min idle with all Radar containers up | RSS/CPU per container (`docker stats`, `/sys/fs/cgroup`), DB calls/min, log growth/h |
| B1 Single screening | 1 Person, 1 Company, each with: all sources / Http only / Browser only / INTERPOL | Time to `screening.completed`, per-source duration (from `source_searches` timestamps), peak RSS |
| B2 Load ramp | 1, 5, 10, 20 concurrent screenings (k6 or equivalent script run from a workstation; **not installed by this audit**) | p50/p95/p99 of `POST /screenings` and of time-to-completed; Kafka consumer lag per topic; error rate; throughput |
| B3 Soak | 1 h at ~50% of the max load that kept lag stable | RSS drift (leak detection), GC counts, Chromium process count, `OOMKilled`/restart count (`docker inspect`) |
| B4 Cache/refresh | Force list refresh while screenings run | Latency delta, memory peak at refresh (old+new list) |
| B5 Poll cost | N open detail pages at 3 s | API p95 for `GET /screenings/{id}`, SQL CPU/DTU |
| B6 Failure | Restart worker mid-run; kill Chromium; stop Kafka 2 min | Redelivery, no lost searches, recovery time |

Tooling (propose only): `dotnet-counters`/`dotnet-monitor` for GC/heap/threadpool; `sar` history if authorized; SQL DMVs (`sys.dm_exec_query_stats`) for the polling queries; k6 script stored under `tests/perf/` (not created). CI: add a Testcontainers-based micro-benchmark/smoke (SQL + Kafka) so it runs on the CI runner, consistent with the team rule not to exclude integration tests from CI. Testcontainers/Mvc.Testing packages are noted as present but unreferenced in the inventory.
Acceptance of the baseline: report with the table above filled, raw data attached, and capacity target *[Pendiente]* proposed to the business.

## 7. Capacity and resilience risks

| Risk | Basis |
|---|---|
| Host headroom: 4.5 GiB available, no swap, neighbours unbounded | [Observed] snapshot; Radar not yet counted |
| Throughput cap per profile: 3 partitions ⇒ max 3 parallel consumers per group regardless of replicas | [Observed] |
| Single instance of API (outbox ordering, maintenance, webhooks lease) and of worker (QA); outbox/maintenance single-instance assumption must be documented | [Observed] README claim vs `READPAST` use |
| Shared Kafka broker: broker loss stops Radar and the other consumers (topology per internal QA VM snapshot (not published), values withheld) | [Observed] |
| Python route not deployed: dead-end searches | PERF-001 |
| No swap + OOM kill of the whole worker kills both profiles at once (Http + Browser in one process) | [Estimate] |
| Disk growth via logs; fragile image pulls (`max-parallel: 1`) | [Observed] |
| Azure SQL tier unknown; constant polling and `NVARCHAR(MAX)` payload reads | [Pendiente] sizing |

## 8. Prioritized optimization roadmap

**Quick wins (days, config/small code)**
1. PERF-001: deactivate INTERPOL until Python worker ships, or release the worker.
2. PERF-006: Docker log rotation. PERF-002: `--shm-size`/Chromium flag + GC hard limit. PERF-008: limits for api/web.
3. PERF-011: gzip + cache headers. PERF-012: healthchecks/restart policy.
4. PERF-015 B0–B1 baseline.

**Medium (weeks)**
5. PERF-003: decouple consumer loop from source wait (bounded in-process parallelism per loop, or dedicated AM loop); raise partitions deliberately.
6. PERF-004/005: streaming reads with size cap; measure list memory; optimize scan only if CPU proves a limit.
7. PERF-007: paginate/slim results; poll back-off. PERF-009/019: batch/parallelize relay and webhooks.

**Long**
8. Capacity model from baseline, autoscale/replica policy per profile, SQL tier right-sizing, retention for payloads.

## 9. Findings

### PERF-001 — INTERPOL (`Python` profile) is active but no worker consumes its topic
- **Type**: Confirmed defect
- **Severity**: High
- **Confidence**: High
- **Evidence**: `src/Radar.Api/Resources/Db/Migration/V20261201000700__interpol_source.sql:10` (active source, timeout 120 s, max concurrency 2); `.github/workflows/cd.yml:40-49` (Python image not built/deployed); `src/Radar.Api/appsettings.json` Maintenance `SearchTimeoutMinutes` 15; `src/Radar.Api/Screening/MaintenanceService.cs:59-96`; `src/Radar.Api/.../SearchTrace.cs:53-58`
- **Impact**: Every Person screening that includes INTERPOL stays Pending/Running until maintenance expires it (≥ 15 min, polled every 30 s); portal polls every 3 s meanwhile; the result is Expired, never real data. Screening completion time is dominated by a source that cannot answer.
- **Affected quality attributes**: Efficiency, Reliability, Functional correctness
- **Recommendation**: Deactivate the source (migration) until the Python worker is deployed, or deploy it; add a startup/health check or catalog guard that refuses to plan searches for a profile with no registered consumer group.
- **Estimated effort**: S
- **Acceptance criteria**: Screening with INTERPOL selected either completes within its source timeout (worker deployed) or never plans the source (deactivated); test covers a profile with no consumer.
- **Related findings**: PERF-017, PERF-015

### PERF-002 — Worker OOM / Chromium crash risk inside a single 1536m cgroup
- **Type**: Potential risk
- **Severity**: High
- **Confidence**: Medium
- **Evidence**: `README.md:792` (only documented limit, `MEMORY_LIMIT_WORKER=1536m`), `README.md:816` (OOMKilled note); `src/Radar.Sources/Browser/PlaywrightBrowserProvider.cs:81-87` (launch args without `--disable-dev-shm-usage`); `src/Radar.Worker/Dockerfile` (no GC settings, no shm); `src/Radar.Sources/Peru/SunatScraper.cs:183` (full-page PNG in memory)
- **Impact**: .NET defaults its heap cap to 75% of the cgroup (~1.15 GB), leaving Chromium and native memory little room; any OOM kills both profiles (Http + Browser) at once; no swap on the VM. Docker's default `/dev/shm` (64 MB) can crash Chromium on heavy pages. Deploy flags are external, so this is unconfirmed [Estimate].
- **Affected quality attributes**: Efficiency, Reliability, Availability
- **Recommendation**: `DOTNET_GCHeapHardLimitPercent` for the worker, `--shm-size` or `--disable-dev-shm-usage`, measure peak RSS (B3), document actual flags used by the external deploy workflow.
- **Estimated effort**: S
- **Acceptance criteria**: Soak test (B3) at the agreed load completes with zero `OOMKilled` and no Chromium crash; flags documented in README.
- **Related findings**: PERF-004, PERF-008

### PERF-003 — Head-of-line blocking and low parallelism in worker consumer loops
- **Type**: Potential risk
- **Severity**: Medium
- **Confidence**: High (mechanism), Low (impact magnitude)
- **Evidence**: `src/Radar.Execution/Messaging/SearchRequestConsumer.cs:51-76` (execute then publish, sequential per loop); `src/Radar.Execution/SearchExecutor.cs:73-103` (per-source semaphore awaited inside the loop); `src/Radar.Worker/appsettings.json:23-49` (Http=3, Browser=1); `src/Radar.Execution/Messaging/WorkerTopicsInitializer.cs:20` (3 partitions)
- **Impact**: At most 3 Http searches in flight per worker (cap 3 per group by partitions) against ~37 sources per screening; one slow source or an Adverse Media search (up to 270 s) holds a loop; waiting on a source semaphore also blocks it. Browser profile is strictly serial (1 loop). Messages keyed by random `search.Id` so partition balance is fine, but parallelism is not.
- **Affected quality attributes**: Efficiency, Scalability
- **Recommendation**: Allow bounded in-flight work per loop (or more consumers up to a measured limit), separate Adverse Media into its own profile/topic, and raise partitions deliberately with a documented scale rule per profile.
- **Estimated effort**: M
- **Acceptance criteria**: B2 shows time-to-completed for a 37-source screening not increasing linearly with concurrent screenings up to the *[Pendiente]* target; lag documented.
- **Related findings**: PERF-014, PERF-016

### PERF-004 — Whole-body downloads and in-memory sanctions caches are unbounded
- **Type**: Potential risk
- **Severity**: Medium
- **Confidence**: Medium
- **Evidence**: `src/Radar.Sources/SourceHttp.cs:24-27,46-48` (reads full body to string/byte[], no size cap); `src/Radar.Sources/Sanctions/CachedValue.cs`, `SanctionsListScraper.cs:43-87` (lists cached in process, 1–168 h); `src/Radar.Sources/ServiceCollectionExtensions.cs:36-47` (HttpClient timeout 100 s, auto-decompression); contrast `Web/SafeWebFetcher.cs:18` (2 MiB cap, good)
- **Impact**: Large XML/CSV lists become UTF-16 strings (~2× size) on the LOH; refresh holds old and new copies; a misbehaving or changed upstream could return an arbitrarily large body. Resident size is unmeasured [Estimate].
- **Affected quality attributes**: Efficiency, Reliability
- **Recommendation**: Cap response size per source (`MaxResponseBytes` setting), stream-parse where practical, measure resident size per list (B4) and set `listCacheHours` accordingly.
- **Estimated effort**: M
- **Acceptance criteria**: Oversized body is rejected with a typed error; measured per-list memory documented; no LOH-driven growth over a 1 h soak.
- **Related findings**: PERF-002, PERF-005

### PERF-005 — Linear fuzzy scan per search over all list entries
- **Type**: Potential risk
- **Severity**: Medium
- **Confidence**: Medium
- **Evidence**: `src/Radar.Sources/Sanctions/SanctionsScreener.cs:39,48-50` (loops all entries and names; `NameSimilarity.MayMatch` only as prefilter); `src/Radar.Sources/Sanctions/SanctionsList.cs:51-64,77` (pre-normalized `IndexedName`s)
- **Impact**: CPU cost grows with list size × searches; ~20 lists per screening; competes with Chromium and GC on a shared VM [Estimate].
- **Affected quality attributes**: Efficiency
- **Recommendation**: Measure scan time per list (B1/B2). If material, add an in-memory token/n-gram prefilter index built at list load (no new service).
- **Estimated effort**: M
- **Acceptance criteria**: Per-list scan p95 documented; if optimized, same matches on the existing test corpus and measured speed-up.
- **Related findings**: PERF-004

### PERF-006 — No Docker log rotation; disk headroom and image churn
- **Type**: Potential risk
- **Severity**: Medium
- **Confidence**: High
- **Evidence**: internal QA VM snapshot (not published), values withheld (Docker log rotation and image housekeeping not evidenced; disk 29 GB, 16 GB free); `src/Radar.Api/appsettings.json:22-31` (Serilog Information level)
- **Impact**: Unbounded container logs can fill the disk, taking down all co-hosted QA services. Radar logs at Information with per-search messages.
- **Affected quality attributes**: Availability, Efficiency
- **Recommendation**: Docker log rotation (max size and max files) at the VM level (VM/IaC team), periodic image prune, alert on disk > *[Pendiente]* %.
- **Estimated effort**: S
- **Acceptance criteria**: `docker info` shows rotation; log directory stays bounded in B3 soak.
- **Related findings**: PERF-008

### PERF-007 — Unpaginated results payload and 3-second polling with multiple queries per call
- **Type**: Potential risk
- **Severity**: Medium
- **Confidence**: Medium
- **Evidence**: `src/Radar.Api/Screening/ScreeningQueries.cs:84-107` (detail: split query, 4 queries + application + outbox lookups); `:109-159` (`GetResultsAsync` loads all `SourceResult` incl. `payload NVARCHAR(MAX)`, findings, evidences, unpaginated); `web/src/app/pages/screening-detail/screening-detail-page.ts:36,193-217` (poll every 3000 ms, no back-off); `V20261201000000__initial_schema.sql` (payload `NVARCHAR(MAX)`)
- **Impact**: Each open detail page = ≥ 6 queries every 3 s; a completed screening with up to ~40 sources × up to 100 matches/60 articles returns one large response. Load scales with open browser tabs [Estimate].
- **Affected quality attributes**: Efficiency, Scalability
- **Recommendation**: Lightweight status endpoint for polling (single query), exponential back-off, return payloads per source on demand or paginate/trim; keep split query only for the final load.
- **Estimated effort**: M
- **Acceptance criteria**: Poll call = 1–2 queries; B5 shows API p95 and SQL cost flat vs. open pages; results response size bounded or paginated.
- **Related findings**: PERF-010

### PERF-008 — Radar added to a shared VM without known limits, no swap, shared Kafka
- **Type**: Potential risk
- **Severity**: Medium
- **Confidence**: Medium
- **Evidence**: internal QA VM snapshot (not published), values withheld (4.5 GiB available, no swap, neighbours' limits unknown; Radar not deployed at snapshot time); `README.md:792` (only the worker limit)
- **Impact**: A neighbour or Radar spike can trigger kernel OOM that kills an arbitrary container; Radar topics add load to a broker shared with other services.
- **Affected quality attributes**: Availability, Efficiency
- **Recommendation**: Apply the budget in section 3; confirm neighbours' limits and Kafka heap; re-snapshot after Radar deploys.
- **Estimated effort**: S
- **Acceptance criteria**: All containers on the VM have explicit limits whose sum fits the host with ≥ *[Pendiente]* % headroom; documented.
- **Related findings**: PERF-002, PERF-006

### PERF-009 — Outbox relay publishes serially inside an open DB transaction
- **Type**: Potential risk
- **Severity**: Low
- **Confidence**: Medium
- **Evidence**: `src/Radar.Api/Infrastructure/Messaging/OutboxRelay.cs:77-134` (`UPDLOCK, READPAST, ROWLOCK`, one `ProduceAsync` awaited per message, `Acks.All`, 3 queries in `MarkRunningAsync`)
- **Impact**: Row locks and the transaction are held across Kafka network I/O; a broker stall (≤ 30 s publish timeout) holds locks and delays all fan-out. Batch of 50 serial acks = latency in screening start. `READPAST` allows multiple instances but ordering/single-instance assumption in README is not fully consistent.
- **Affected quality attributes**: Efficiency, Reliability
- **Recommendation**: Produce the batch concurrently and await together, or claim-then-publish-then-mark; document single-instance assumption.
- **Estimated effort**: M
- **Acceptance criteria**: Relay of 40 messages within one batch completes in about one broker round trip (measured); no lock held beyond DB operations.
- **Related findings**: PERF-010

### PERF-010 — Constant database polling from hosted services
- **Type**: Potential risk
- **Severity**: Low
- **Confidence**: Medium
- **Evidence**: `appsettings.json:22-68` (relay 1 s, webhooks 2 s, maintenance 30 s); indexes `ix_outbox_messages_unpublished`, `ix_source_searches_open`, `ix_webhook_deliveries_pending` (filtered, so each poll is cheap)
- **Impact**: ~1.5 queries/s per API instance at idle; with Azure SQL (tier unknown) this can prevent auto-pause/cost savings and scales linearly with instances.
- **Affected quality attributes**: Efficiency, Cost
- **Recommendation**: Idle back-off in relay/webhooks (e.g., 1 s → 10 s when empty); measure in B0.
- **Estimated effort**: S
- **Acceptance criteria**: Idle DB call rate reduced and measured in B0 without affecting screening latency.
- **Related findings**: PERF-009, PERF-007

### PERF-011 — Static assets served without compression or cache headers
- **Type**: Recommendation
- **Severity**: Low
- **Confidence**: High
- **Evidence**: `web/nginx.conf.template:1-30` (whole file: no `gzip` directive; the only `Cache-Control` is `no-store` at `:20`, none for hashed assets); host reverse proxy compression/caching settings need review (internal QA VM snapshot (not published), values withheld); `web/angular.json:57` (`outputHashing: all`); local `web/dist` main chunk ~612 KB raw (may be stale)
- **Impact**: ~0.6–0.8 MB per cold load uncompressed; hashed assets re-validated needlessly. Small for an internal portal but trivial to fix.
- **Affected quality attributes**: Efficiency
- **Recommendation**: See section 5 (nginx).
- **Estimated effort**: S
- **Acceptance criteria**: `curl -I` shows `Content-Encoding: gzip` for JS/CSS and immutable caching for hashed files; `index.html` no-cache.
- **Related findings**: none

### PERF-012 — No HEALTHCHECK; restart policy, shm and stop grace not defined in repo
- **Type**: Recommendation
- **Severity**: Low
- **Confidence**: High
- **Evidence**: `src/Radar.Api/Dockerfile:1-19`, `src/Radar.Worker/Dockerfile:1-23`, `web/Dockerfile:1-25` (whole files; grep for `HEALTHCHECK` returns no match); `.github/workflows/deploy.yml:28-33` delegates to external `fv-repository-workflow@7b2d27f` (run flags not visible)
- **Impact**: Docker cannot detect a hung process; recovery relies on external logic that was not inspected.
- **Affected quality attributes**: Availability, Operability
- **Recommendation**: Section 5.
- **Estimated effort**: S
- **Acceptance criteria**: Containers report healthy/unhealthy; restart policy and stop timeout documented and verified via `docker inspect`.
- **Related findings**: PERF-002

### PERF-013 — Dockerfile build/cache inefficiencies and unpinned dev base
- **Type**: Recommendation
- **Severity**: Low
- **Confidence**: High
- **Evidence**: `src/Radar.Api/Dockerfile:5-6` and `src/Radar.Worker/Dockerfile:4` (`COPY . .` precedes the restore/publish step ⇒ no restore layer cache); `src/Radar.Worker/Dockerfile:10-23` (Chromium + `apt upgrade` in one large layer); `compose.yaml:10` (`mssql/server:2022-latest`); `.dockerignore` present and sound (context ≈ 1.7 MB)
- **Impact**: Longer builds, larger pulls on a VM whose pulls already failed in parallel. Runtime impact none.
- **Affected quality attributes**: Efficiency (build/deploy), Reproducibility
- **Recommendation**: Restore layer first; pin SQL tag; keep `upgrade` for the Trivy gate (do not remove).
- **Estimated effort**: S
- **Acceptance criteria**: Code-only change rebuild reuses restore layer; compose pinned.
- **Related findings**: PERF-012

### PERF-014 — Adverse Media searches are heavy and long-running (hypothesis)
- **Type**: Hypothesis
- **Severity**: Low
- **Confidence**: Low
- **Evidence**: `src/Radar.Sources/AdverseMedia/AdverseMediaScraper.cs:75-106` (up to 60 articles full text, `maxPages` 4, 30 classification calls at concurrency 4, 6 min Foundry client timeout vs 270 s budget); taxonomy embedded in each AM outbox message
- **Impact**: Occupies 1 of 3 loops for up to 270 s; memory from article bodies (≤ 2 MiB each via `SafeWebFetcher`) plausible but unmeasured; Foundry cost/latency outside scope.
- **Affected quality attributes**: Efficiency, Cost
- **Recommendation**: Measure in B1; align Foundry timeout with the 270 s budget; consider dedicated profile (PERF-003).
- **Estimated effort**: S
- **Acceptance criteria**: AM duration p95 and peak RSS documented.
- **Related findings**: PERF-003

### PERF-015 — No performance tests, baseline, or capacity target
- **Type**: Recommendation
- **Severity**: Medium
- **Confidence**: High
- **Evidence**: absence claim, from two searches: directory listing of `tests/` (only `Radar.ArchitectureTests`, `Radar.UnitTests`) and a grep of `tests/` for `NBomber|BenchmarkDotNet|k6|LoadTest|Stopwatch` (0 matches); no metrics provided; capacity not defined in inputs
- **Impact**: Every number in this report is an estimate; capacity and SLAs cannot be verified.
- **Affected quality attributes**: Efficiency, Observability
- **Recommendation**: Execute section 6; business to define capacity and latency targets *[Pendiente]*.
- **Estimated effort**: M
- **Acceptance criteria**: Baseline report exists; targets agreed; CI smoke benchmark (Testcontainers) runs on the runner.
- **Related findings**: all

### PERF-016 — Catalog `maxConcurrency` changes apply only after worker restart
- **Type**: Potential risk
- **Severity**: Low
- **Confidence**: High
- **Evidence**: `src/Radar.Execution/SearchExecutor.cs:22-23,39` (semaphore created from the first request's `MaxConcurrency` and kept)
- **Impact**: Operator tuning in the admin portal appears to work but does not take effect until restart; hampers incident response.
- **Affected quality attributes**: Operability, Efficiency
- **Recommendation**: Rebuild the semaphore when the value changes, or document the restart requirement in the portal/README.
- **Estimated effort**: S
- **Acceptance criteria**: Test changes the value mid-run and observes the new limit.
- **Related findings**: PERF-003

### PERF-017 — Python worker readiness gaps if deployed
- **Type**: Potential risk
- **Severity**: Low
- **Confidence**: Medium
- **Evidence**: `workers/python/radar_worker/kafka_io.py:30-51` (`flush(30)` per publish, single shared producer), `:54-62` (`max.poll.interval` = budget + 120 s), `settings.py:19` (2 consumers), `executor.py:33,83-86` (blocking per-source semaphore in consumer thread); unpinned deps, no lock file; image not released
- **Impact**: Same head-of-line behaviour as PERF-003 with 2 threads; per-message flush adds latency; unpinned deps make performance non-reproducible.
- **Affected quality attributes**: Efficiency, Reproducibility
- **Recommendation**: Pin dependencies; async `produce` + delivery callback; set limits (e.g., 256m) before first deploy.
- **Estimated effort**: M
- **Acceptance criteria**: Locked dependencies; INTERPOL measured in B1 before activation.
- **Related findings**: PERF-001

### PERF-018 — Admin listings load whole lookup tables per request
- **Type**: Potential risk
- **Severity**: Low
- **Confidence**: Medium
- **Evidence**: `src/Radar.Api/Admin/ExecutionAdministration.cs:51-52` (all applications and tenants into dictionaries per page); `UserAdministration.cs:14` (unpaginated users)
- **Impact**: Negligible at current size; grows with tenants/users. EY-admin screens only.
- **Affected quality attributes**: Efficiency
- **Recommendation**: Restrict lookups to ids in the page (`Contains`), paginate users.
- **Estimated effort**: S
- **Acceptance criteria**: Lookups limited to page ids; users endpoint paginated.
- **Related findings**: none

### PERF-019 — Webhook dispatcher delivers sequentially; batch time can exceed its lease
- **Type**: Potential risk
- **Severity**: Low
- **Confidence**: Medium
- **Evidence**: `src/Radar.Api/Notifications/WebhookDispatcher.cs:59-96` (sequential `foreach`, per-delivery timeout up to 10 s, batch 20; lease = 2×timeout + 30 s = 50 s)
- **Impact**: One slow receiver can delay others (worst case 20×10 s = 200 s); with more than one API instance, deliveries not reached before the lease ends may be taken twice (at-least-once is documented, so only waste).
- **Affected quality attributes**: Efficiency, Reliability
- **Recommendation**: Bounded parallel delivery per application, or per-delivery lease renewal.
- **Estimated effort**: S
- **Acceptance criteria**: Test with a slow receiver shows other deliveries not delayed beyond one timeout.
- **Related findings**: PERF-009

### Summary by severity
Critical 0 · High 2 (PERF-001, 002) · Medium 7 (PERF-003, 004, 005, 006, 007, 008, 015) · Low 10 (PERF-009, 010, 011, 012, 013, 014, 016, 017, 018, 019). Total 19.

## 10. Areas not inspected and limitations

- **No measurements** of any kind (CPU, memory, latency, throughput); all quantitative statements are estimates.
- **Radar runtime on the VM**: not present in the snapshot; real limits, restart policy, shm, networks and port bindings of Radar containers unknown.
- **Neighbour containers**: limits and restart policies unknown (snapshot incomplete); Kafka heap not visible.
- **External code**: the chassis package (Kafka consumer loop timeouts, health checks, OTEL, pagination implementation, shutdown timeout), `fv-repository-workflow` deploy flags, the platform IaC (reverse proxy and Docker configuration) were not read.
- **Azure SQL tier/DTU/vCores** unknown; query plans not executed (no DB access).
- `sar` history not accessed (authorization not available).
- `web/dist` was present locally from an earlier build; bundle sizes may not match current `main`. No build was run.
- Not deeply read: `SunatDebtScraper`, `OffshoreLeaksScraper`, `XlsxReader`, `CslFeed` download handling; individual source parsers beyond the representative ones above; `PJ`/INTERPOL scrapers' CPU behaviour.
- Security observations in the snapshot (firewall, SSH settings) are outside this audit's scope and were not analysed.
- Capacity targets, SLAs and expected volume: *[Pendiente]*.
