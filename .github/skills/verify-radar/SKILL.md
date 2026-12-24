---
name: verify-radar
description: Prove that a change to Integrity Radar works. Use after any code, config, migration, CI or portal change and before opening or updating a PR. Picks the checks by changed area, runs them, drives the affected behaviour locally when needed, and reports the evidence.
---

# Verify Radar

Goal: evidence, not belief. A change is verified when the checks for every touched area pass **and** the
behaviour the change targets has been exercised. Report exactly what ran and what did not.

## 1. Pick checks by changed area

Run `git diff --name-only origin/main...` and select every row that matches.

| Changed | Run (from repo root unless noted) |
| --- | --- |
| Any `*.cs`, `*.csproj`, `*.props`, migrations | `dotnet build Radar.slnx` then `dotnet test Radar.slnx` |
| DB, migrations, outbox, Kafka, webhooks | integration tests (Testcontainers, need Docker; part of `dotnet test Radar.slnx` once the integration project from WP-04 exists). Never skip silently; if Docker is unavailable, say so in the PR |
| `src/Radar.Contracts`, routes, webhook/Kafka payloads | the above + compare `http://localhost:5160/openapi/v1.json` (or the committed contract, once it exists) and update the TS/Python mirrors |
| `web/**` | in `web/`: `pnpm test -- --watch=false`, `pnpm build`, `pnpm exec prettier --check <touched files>` |
| `workers/python/**` | in `workers/python/`: `pytest` |
| `.github/workflows/**`, Dockerfiles, `compose.yaml` | static review only; state that the pipeline is verified by the PR run. Do not build or push images, do not deploy |
| Docs only | nothing to run |

A failing architecture test means the code is wrong, not the rule.

## 2. Drive the behaviour (when the change is observable at runtime)

1. **Launch**: `./scripts/radar.ps1` (add `-NoWeb` / `-NoPython` when not needed). `./scripts/radar.ps1 Status` to check.
2. **Doctor**: `GET http://localhost:5160/health/ready` and `http://localhost:5161/health/ready` return healthy. If
   not, read `.logs/` before anything else.
3. **Drive** the feature using the map below (README "Probar en Swagger" has headers and sample bodies).
4. **Prove**: capture status codes, the relevant response fields, log lines or a portal screenshot description.
5. **Clean up**: `./scripts/radar.ps1 Stop`. Leave no test data that other checks depend on.

Never call QA or any shared environment, and never use real subject data beyond the README samples.

## 3. Behaviour map

| Area | How to exercise | Expected |
| --- | --- | --- |
| Tenant context | `GET /api/v1/tenant` with and without `X-Radar-Tenant` | 200 with tenant; 400 `TENANT_REQUIRED` without |
| Screening flow | `POST /api/v1/screenings` (README sample) → poll `GET /screenings/{id}` → `GET /screenings/{id}/results` | 201; reaches `Completed`/`CompletedWithErrors`; results with `riskLevel` and per-source findings |
| Source selection | same POST with `"sources"` not enabled for the tenant | 422 `SOURCE_NOT_ENABLED` |
| Idempotency | repeat POST with the same `Idempotency-Key` and body | same screening returned |
| Creation limit | with `Radar__RateLimiting__Enabled=true` and `Radar__RateLimiting__CreationsPerMinute=2`, three `POST /api/v1/screenings` for one tenant, then one for another | third gets 429 `RATE_LIMITED` with `Retry-After`; other tenant gets 201 |
| Cancellation | `POST /screenings/{id}/cancel` while pending | searches end `Failed` with `ErrorCode=Cancelled` |
| Evidence | `GET /api/v1/evidences/{id}/content` from `evidences[]`; portal detail page | file downloads; portal can open it (UX-001) |
| Webhooks | application with webhook configured; complete a screening | signed `screening.completed` delivered; private/internal URLs rejected (SEC-002) |
| Admin | `/api/v1/admin/*` with admin vs operator roles | operators get 403; admin lists paginate |
| Auth | outside Development: no token → 401; wrong role → 403 | dev header auth never active outside Development (SEC-001) |
| Portal | `http://localhost:4300`: new screening, results, detail, admin pages | keyboard-only path works; focus visible; no console errors |
| Python worker | INTERPOL source screening with `-NoPython` off | message consumed, result stored, poison messages bounded |

Keep this map current: when a PR adds or changes a behaviour, update its row in the same PR.

## 4. Report

Add to the PR under **Verification**: commands run with pass/fail counts, behaviours driven with observed
results, and anything not verified with the reason.
