# Remediation backlog

Source: [`99-consolidated-report.md`](99-consolidated-report.md) (107 consolidated findings, roadmap §8, decisions §9).
Each **work package (WP)** is one issue, delivered in one or more small PRs to `main` (trunk-based). The acceptance criteria of its findings (in the area reports)
are the definition of done. Use the `fix-audit-finding` skill to execute a WP and `verify-radar` to prove it.

**Owners**

| Track | Owner | GitHub | Scope |
| --- | --- | --- | --- |
| **Identity & delivery** | Jhon Galvez | @20230297716_EYGS | Entra ID login, authorization scope, CI/CD, images, deployment configuration (WP-01 … WP-11) |
| **Application** | Patrick Minan | @20230167339_EYGS | API, worker, sources, contracts, Python worker code, portal (WP-12 … WP-31) |

Each WP has a GitHub issue (label `audit`) assigned to its owner. Collision files are reviewed by both.

**Status values**: `Todo`, `In progress`, `In review` (last PR open), `Done`, `Blocked` (say why).

**Rules**

- Respect `Depends on`. Integration-test foundation (WP-04) goes before behavioural changes in the async pipeline.
- A WP with an **Open** decision is blocked: ask the decision owner; do not pick an option in code.
- When a fix touches a **collision file**, keep the change minimal there and request review from the other owner (Jhon or Patrick).

## Decisions

Full options and recommendations in the consolidated report §9.

| ID | Topic | Status | Blocks |
| --- | --- | --- | --- |
| D-1 | INTERPOL (Python) needed now? Recommended: deactivate until WP-08 | Decided (Patrick): deactivate INTERPOL until WP-08 | WP-12, WP-08 |
| D-2 | QA authentication: Entra ID (app registration exists); restrict network access until it is live | Decided | — |
| D-3 | Applications sharing a tenant may see each other's data? | Open | WP-05 |
| D-4 | Capacity targets | Decided, replaced by per-class targets and per-tenant quotas in ADR 0011 (2026-12-07) | WP-29 |
| D-5 | Contract format (recommended OpenAPI + JSON Schema in `contracts/`) | Decided: OpenAPI + JSON Schema in `contracts/` | WP-19, WP-20 |
| D-6 | English-only API contract text | Decided (Patrick): English text with stable `code`; the portal localises by `code` | WP-24 |
| D-7 | Deprecation period for v1 renames | Decided (Patrick): no v1 renames; any rename goes to a future v2 | WP-24 |
| D-8 | Azure AI Foundry data flow approval | Open | WP-31 |
| D-9 | Audit trail and retention | Open | WP-31 |
| D-10 | Global vs per-process source concurrency | Decided (global, ADR 0003) | WP-29 |
| D-11 | Worker deployment units (Http vs Browser) | Open | WP-09 (ARCH-009 only) |
| D-12 | Python worker governance (recommended same repo, full CI/CD) | Decided (Jhon, #82): same repo, full CI/CD | WP-08 |
| D-13 | Ordering requirements across searches | Decided (#80): no global order, only per partition key | WP-22 (ARCH-003 only) |
| D-14 | More than one API instance? | Decided: yes, proven by MultiInstanceTests (ADR 0004) | WP-30 (ARCH-007 only) |
| D-15 | Mandatory EY design system? | Decided: no confirmed mandate; in-house kit on CDK (ADR 0002), revisitable | WP-28 |
| D-16 | Idempotency-key retention and scope | Decided (Patrick): 24 h retention, scoped per application + tenant + key, configurable (`Radar:Maintenance:IdempotencyKeyRetentionHours`) | WP-25 (API-016), WP-27 (UX-006) |
| D-17 | Maximum file size for CODE-009 (large classes) | Open (raised in #99) | WP-30 (CODE-009 only) |

## Collision files

| File | Shared by | Note |
| --- | --- | --- |
| `src/Radar.Api/RadarApiConfiguration.cs` | WP-01, WP-05 (auth) / WP-13, WP-22 (HTTP clients, webhooks) | Merge Jhon's auth changes first when both are open |
| `web/nginx.conf.template`, `web/Dockerfile` | WP-01 (Entra runtime config) / WP-16 (headers, compression) | Separate `location`/header blocks |
| `src/Radar.Api/Resources/Db/Migration/` | WP-02, WP-06 / WP-12, others | New scripts only; rebase to keep timestamps ordered |
| Integration test project | WP-04 creates it / WP-18, WP-22 add cases | WP-04 first |
| OpenAPI contract | WP-19 generates and commits / WP-10 gates it in CI | WP-19 first |
| `README.md`, `CHANGELOG.md` | everyone | Small, section-local edits |

## Overview

Traceability matrix: work package → findings → issue → merged PRs → status. Statuses checked against GitHub on 2026-12-06
(issues, merged PRs and their "Findings closed" sections). **Summary:** 33 work packages, 26 `Done`, 7 `Blocked`
(4 by an open decision, 3 by infrastructure or a human step); none `Todo` or `In review`.

| WP | Issue | Title | Owner | Phase | Findings | Depends on | Decisions | PRs (merged) | Status |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| WP-00 | — | Agent instructions and audit in repo | Jhon + Patrick | P1 | CODE-018 | — | — | #53 | Done |
| WP-01 | #22 | QA on Entra ID, no Development auth | Jhon | P0 | SEC-001 (+API-023) | — | — | #57, #76 | Done |
| WP-02 | #23 | Remove committed third-party credentials | Jhon | P0 | SEC-004 | — | — | — | Blocked (rotation of the third-party credentials by their owners) |
| WP-03 | #24 | Remove the hotfix Trivy bypass | Jhon | P0 | SEC-009 | — | — | #61 | Done |
| WP-04 | #25 | Integration-test foundation in CI | Jhon | P0/P2 | CODE-003 (+ARCH-016, SEC-006) | — | — | #59 | Done |
| WP-05 | #26 | Authorization scope and portal guards | Jhon | P1 | API-011, UX-004, SEC-008, SEC-005 | WP-01 | D-3 | #107, #108 | Blocked (D-3): API-011, SEC-008 and UX-004 done; SEC-005 waits for D-3 |
| WP-06 | #27 | Development-only seeds | Jhon | P1 | SEC-014 | WP-01 | — | #81, #89 | Done |
| WP-07 | #28 | Security gates | Jhon | P2 | SEC-011, CODE-010, SEC-017 | — | — | #84 | Done |
| WP-08 | #29 | Python worker CI/CD | Jhon | P2 | SEC-010 (+CODE-001, ARCH-014), PERF-017 | WP-20 | D-1, D-12 | #82 | Done (PERF-017 B1 measurement when INTERPOL is reactivated) |
| WP-09 | #30 | Runtime and container configuration | Jhon | P1 | PERF-002, PERF-006, PERF-008, PERF-012, PERF-013, SEC-012, ARCH-009 | — | D-11 | #71, #124 | Blocked (D-11; QA soak B3): PERF-012, PERF-013, SEC-012 done; PERF-002, PERF-006, PERF-008 need the B3 soak and the disk-headroom %; ARCH-009 waits for D-11 |
| WP-10 | #31 | OpenAPI breaking-change gate | Jhon | P2 | API-012 (gate) | WP-19 | — | #79 | Done |
| WP-11 | #32 | Kafka transport security | Jhon | P3 | SEC-015 | — | — | — | Blocked (Kafka TLS/SASL infrastructure and a Chassis change) |
| WP-12 | #33 | INTERPOL dead end | Patrick | P0 | ARCH-001 (+PERF-001, API-022) | — | D-1 | #100 | Done |
| WP-13 | #34 | SSRF-safe outbound HTTP | Patrick | P1 | SEC-002 (+API-001), SEC-003 | — | — | #55, #56 | Done |
| WP-14 | #35 | Python worker robustness | Patrick | P1 | SEC-016, ARCH-004 (+CODE-013), CODE-017 | — | — | #58 | Done |
| WP-15 | #36 | Evidence download in the portal | Patrick | P1 | UX-001 | — | — | #64 | Done |
| WP-16 | #37 | Portal nginx hardening | Patrick | P1 | SEC-013 (+UX-022), PERF-011 | — | — | #62 | Done |
| WP-17 | #38 | Source-name encoding fix | Patrick | P1 | ARCH-015 | — | — | #60 | Done |
| WP-18 | #39 | Orchestration unit tests | Patrick | P2 | CODE-002 | — | — | #65, #66, #67 | Done (follow-up #69) |
| WP-19 | #40 | Committed OpenAPI contract and docs | Patrick | P2 | API-012 (contract), API-018, API-026, UX-021 | — | D-5 | #73 | Done |
| WP-20 | #41 | Shared message schemas and mirrors | Patrick | P2 | API-013 (+ARCH-005, CODE-012), API-014, ARCH-010 | WP-19 | D-5 | #75 | Done |
| WP-21 | #42 | Portal accessibility foundations | Patrick | P2 | UX-002, UX-003, UX-008, UX-010, UX-011, UX-012, UX-027, UX-018, UX-023 | — | — | #83 | Done |
| WP-22 | #43 | Async pipeline robustness | Patrick | P3 | ARCH-003 (+PERF-009), ARCH-002, ARCH-012, API-003 (+PERF-019), API-004, PERF-010 | WP-04, WP-18 | D-13 | #80 | Done |
| WP-23 | #44 | Webhook contract evolution | Patrick | P3 | API-002, API-005, API-006 | WP-19 | — | #77 | Done (API-005 multi-endpoint: follow-up #78) |
| WP-24 | #45 | English contract text and vocabulary | Patrick | P3 | API-007 (+CODE-005), CODE-006 (+API-017), CODE-004, CODE-007, CODE-014 | WP-19 | D-6, D-7 | #88 | Done |
| WP-25 | #46 | Pagination and API semantics | Patrick | P3 | API-010 (+UX-016), API-025 (+PERF-007), API-008, API-009, API-015, API-016, API-019, API-020, API-021, API-024, PERF-018 | WP-19 | D-16 | #90 | Done |
| WP-26 | #47 | Pipeline observability | Patrick | P3 | ARCH-011 | — | — | #91 | Done |
| WP-27 | #48 | Portal UX robustness | Patrick | P3 | UX-005, UX-006, UX-007, UX-009, UX-017, UX-020, UX-028, UX-029 (UX-025 moved to WP-32) | WP-21 | D-16 | #92 | Done |
| WP-28 | #49 | Portal structure and UI kit | Patrick | P4 | UX-019, UX-014, UX-015, UX-013, UX-024, CODE-019 | WP-21 | D-15 | #94, #95, #96, #105 | Done |
| WP-29 | #50 | Performance baseline and capacity | Patrick | P4 | PERF-015, PERF-003, PERF-004, PERF-005, PERF-014, ARCH-006 (+PERF-016) | WP-04 | D-4, D-10 | #98, #140, #143, #144, #145, #146, #147, #148, #149, #150, #152, #153, #154, #157, #158, #161, #163, #165, #169 | In progress: ARCH-006, PERF-004, PERF-005, PERF-016 done; first QA baseline run 2026-12-07 under the VM team's authorisation (`docs/performance.md`); ADR 0011 accepted with the per-class targets and quotas that replace D-4; step 1 (deadline from dispatch), the background launch of monitoring runs and the worker retries with jitter merged, all off by default. Steps 2–4 merged (#148 priority, #150 fair share, #147 paced monitoring release, #149 creation limit), all off by default. QA run with steps 1–4 on (2026-12-08): 0 of 2 840 sources expired (34 % in the baseline), burst done in 7.9 min, ~340 sources/min; Google News failed ~51 % of the AM queries (503/429), and later blocked the QA VM's IP even without load. Step 7 merged: partial AM results (#152) and per-host pace and circuit breaker for the news providers (#153, off by default). Step 5 merged (#154, bulkhead: `Slow` profile for AM and GOBPE, routed by configuration, off by default). QA run with steps 1–5 and 7 on (2026-12-10): 0 expired; the `Slow` lane (AM, GOBPE) finished in 4.2 min; the Google circuit opened at the start and left 120 of 120 AM results partial (Bing only), without a new IP block; the French list (FR) was down and each FR search waited 45–60 s, which held the `Http` lane for 29 min (fix: #157, fail fast after a failed list download). ADR 0012 phase 1 merged (#158, a partial result is never reused from the cache). ADR 0012 phase 0: QA has no real usage and there is no production, so cross-tenant reuse (phase 2) is paused; phase 3 (previous result as source input, tenant scope) goes ahead because monitoring re-screens each portfolio with `Refresh = true`; phase 3a (the search request carries the previous result, off by default) merged (#163); phase 3b (AM and GOBPE reuse previous classifications) merged (#165); phase 3c (AM reuses resolved Google links, and the worker logs the reuse counts of each search) merged (#169). Pending: the QA run with #157 and a decision on the Google pace, an interactive screening during a monitoring run with `docker stats`, ADR 0011 step 6 (operations), and PERF-003 loop concurrency (needs a Chassis change) |
| WP-30 | #51 | Code health and records | Patrick | P4 | CODE-008, CODE-009, CODE-011, CODE-015, CODE-016, ARCH-007, ARCH-008, ARCH-017 | — | D-14, D-17 | #99 | Blocked (D-17): all done except the CODE-009 size threshold |
| WP-31 | #52 | Data protection | Patrick | P3 | SEC-007, SEC-018 (+ARCH-013) | — | D-8, D-9 | — | Blocked (D-8, D-9); Foundry stays off by default, so no subject data is sent today |
| WP-32 | #72 | Login screen and Entra sign-in error handling | Jhon | P1 | UX-025 (moved from WP-27) | WP-01 | — | #74 | Done |

**Follow-ups outside the work packages**

| Issue | Title | Origin | Owner | Status |
| --- | --- | --- | --- | --- |
| #69 | Pending core test coverage (OutboxRelay with Kafka, ScreeningService, SafeWebFetcher, ApplicationAdministration, RequestContextFilter) | WP-18 | Unassigned | Todo |
| #78 | Several webhook endpoints per application | WP-23 (API-005) | Unassigned | Todo (needs design) |
| #109 | Power BI dashboards for third parties and search usage | Product ([ADR 0010](../adr/0010-tableros-power-bi.md)) | Jhon | Blocked (Power BI capacity, gateway, IT authorisation, WP-31): data base done in #110, #112, #113, #114, #115 |

## Work package notes

Only what is not already in the findings. Read each finding in full before starting.

### Identity & delivery — Jhon Galvez (@20230297716_EYGS)

- **WP-01** Startup guard: the API refuses to start with header (development) authentication outside Development.
  QA config drops `ASPNETCORE_ENVIRONMENT=Development` and sets `Jwt__*` and the portal `RADAR_ENTRA_*` values only
  through the `APP_ENV_*` environment secrets. Update README "Login (Entra ID)" and "Despliegue (QA)". Human steps:
  Entra app registration, app roles, secret values.
- **WP-02** New migration that removes the values; rotation of the credentials with the provider is a human step and
  must happen first. Values move to configuration/secrets. Do not quote the old values anywhere.
- **WP-04** Create the integration test project with `Testcontainers.MsSql` (and Kafka/Azurite containers as needed),
  one passing smoke test (API boots, migrations apply), and remove `Category!=Integration` from `.github/workflows/ci.yml`.
- **WP-05** `GET /me/projects` returns only what the caller may see; route guards in the portal; link portal users by a
  verified identifier, not by email claim. Application-level isolation (SEC-005) only after D-3.
- **WP-09** Deploy-side configuration only (GC heap limit, shm size, log rotation, healthchecks, restart policy, stop
  grace). Splitting worker units (ARCH-009) waits for D-11 and measurements.

### Application — Patrick Minan (@20230167339_EYGS)

- **WP-12** Until D-1 is decided: the planner must not create searches for a profile with no running consumer; a
  migration deactivates INTERPOL if D-1 says so.
- **WP-13** Reuse `src/Radar.Sources/Web/PublicAddressPolicy.cs` for webhook URLs at registration and at send time
  (DNS rebinding). Source `settings` are redacted in responses.
- **WP-14** Coordinate with WP-08 (Jhon) so CI runs the new tests.
- **WP-18** Cover `SearchExecutor`, `SearchResultsIngestor`, expiry, cancellation, `OutboxRelay` and the webhook
  dispatcher (consolidated §10).
- **WP-19** Generate the contract from the running API, commit it (location per D-5), document `type`/`instance` and
  error `code`s. WP-10 then gates it in CI.
- **WP-21** Use `@angular/cdk` dialog/overlay/a11y; add automated accessibility checks to the web tests.
- **WP-22** Needs integration tests from WP-04; write the failing integration test first for each behaviour.
- **WP-29** Baseline runs only in local/QA with written authorisation from the VM owner; never against production.

## Changelog of this backlog

- Created from the audit at commit `20705f1`.
- 2026-12-06: overview turned into a traceability matrix (merged PRs per WP, partial progress of blocked WPs, WP-32 and follow-ups added); WP-29 and WP-30 moved from `In review` to `Blocked` (no open PR); D-12 and D-13 marked as decided; D-17 added.
- 2026-12-07: D-4 decided through ADR 0011 (per-class targets and per-tenant quotas); WP-29 progress updated.
- 2026-12-08: WP-29 steps 2–4 merged and measured in QA with the options on (`docs/performance.md`).
