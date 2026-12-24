# Integrity Radar — REST API & Integration Audit

Repository: `ey-org/fv-integrity-ai-radar-service`, branch `main`. Read-only static audit. Nothing was run, installed or deployed. Values marked *[Pendiente]* are pending business definition. No secrets were read or reproduced.

Evidence convention: `path:line` is approximate (±3 lines). **Confirmed defect** = verified in code. **Potential risk** = code supports it, impact depends on usage. **Hypothesis** = not verified (see §11). **Recommendation** = improvement with no current defect.

---

## 1. Scope and method

Inspected: every controller in `src/Radar.Api`, DTOs/rules/services for Screening and Admin, `Notifications/*` (webhooks), `RadarApiConfiguration.cs`, `RadarErrors.cs`, `InvalidRequestResponse.cs`, `RequestContextFilter.cs`, `TenantRules.cs`, security files, `appsettings.json`, `Radar.Contracts` (Kafka messages, `EventTypes`, `ContractJson`), `SearchResultsConsumer`, `SearchResultsIngestor`, `KafkaSearchResultPublisher`, Python `contracts.py` / `kafka_io.py`, web `radar-api.ts` / `radar.models.ts` / `nginx.conf.template`, migrations (idempotency and webhook tables), tests (`tests/`), README endpoint/error/webhook/limits/deploy sections.

## 2. Complete API inventory

All routes are under `/api/v{version}` (URL-segment versioning, `ApiVersion(1.0)`, `ReportApiVersions=true`). A single version (v1) exists. An architecture test (`EndpointTests.cs:55`) enforces `[ApiController]`, `[ApiVersion]` and a `[Route]` starting with the versioned prefix.

### 2.1 Public / machine-to-machine

| Route | Method | Policy | Request → response | Notes / consumers |
| --- | --- | --- | --- | --- |
| `/screenings` | POST | `CreateScreenings`, tenant-scoped | `CreateScreeningRequest` (+`Idempotency-Key`, `X-Radar-Tenant`) → 201 `Screening` + `Location`; replay → 200 + `Idempotency-Replayed: true` | iHub / iHub AI / Integrity+ (external, not inspected) and web portal |
| `/screenings` | GET | `ReadScreenings` | filters `status`, `externalReference`; `page` (0-based), `size` (20 default / 100 max), `sortBy`, `sortDirection` → `PageResponse<ScreeningSummary>` | web portal |
| `/screenings/{id:guid}` | GET | `ReadScreenings` | → `Screening` (with `links`) | polling alternative to webhook |
| `/screenings/{id}/cancel` | POST | `CreateScreenings` | → 200 `Screening`; idempotent | action verb |
| `/screenings/{id}/results` | GET | `ReadScreenings` | → source results with opaque `payload` (`JsonElement` + `payloadSchemaVersion`), findings, evidences; unpaginated | |
| `/evidences/{id}/content` | GET | `ReadScreenings` | file stream, `Content-Disposition: attachment`, `nosniff`, CSP `sandbox` | web portal (evidence `href`) |
| `/sources` | GET | `ReadCatalog` | unpaginated array, tenant-scoped | |
| `/risk-categories` | GET | `ReadCatalog` | array | |
| `/tenant` | GET | `ReadCatalog` | tenant view | |
| `/tenant/sources` | PUT | `SelectSources` | replaces the tenant's source selection | |

### 2.2 Portal / admin

| Route | Method | Policy | Notes |
| --- | --- | --- | --- |
| `/me` | GET | `ReadCatalog`, not tenant-scoped | current principal |
| `/me/projects` | GET | `ReadCatalog` | lists ALL active applications and their active tenants (API-011) |
| `/admin/applications` | GET (paged, `active` filter), POST | `ManageTenants` | |
| `/admin/applications/{code}` | GET, PATCH | `ManageTenants` | merge semantics, empty string clears |
| `/admin/applications/{code}/tenants` | PUT | `ManageTenants` | replaces collection, returns parent view |
| `/admin/applications/{code}/tenants/{tenant}/sources` | PUT | `ManageTenants` | replaces collection |
| `/admin/tenants` | GET (paged), POST | `ManageTenants` | |
| `/admin/tenants/{code}` | GET, PATCH | `ManageTenants` | |
| `/admin/sources` | GET (unpaged array) | `ManageSources` | |
| `/admin/sources/{code}` | PATCH, DELETE | `ManageSources` | |
| `/admin/users` | GET (unpaged array), POST | `ManageTenants` | no `GET {id}` |
| `/admin/users/{id:guid}` | PATCH | `ManageTenants` | |
| `/admin/executions` | GET (paged; `application`, `tenant`, `status`) | `ManageTenants` | really "admin screenings" |

### 2.3 Cross-cutting behaviour

- **Auth**: Entra Bearer when `Jwt:Enabled`. The calling application is resolved from `azp`/`appid` mapped to `applications.entra_app_id`. Otherwise (Development only) `DevelopmentAuthenticationHandler` reads `X-Radar-Application`, `X-Api-Key`, `X-Radar-Roles`, and grants all roles when the roles header is absent. QA currently runs Development (README "Despliegue (QA)").
- **Tenant selection**: `X-Radar-Tenant` header (`TenantRules.Choose`); implicit when the application has one active tenant.
- **Roles**: `Screenings.Create`, `Screenings.Read`, `Sources.Select`, `Sources.Manage`, `Tenants.Manage`.
- **Errors**: RFC 9457 `application/problem+json` through the chassis with `code` and `traceId`; model-binding errors add an `errors` map (`InvalidRequestResponse`). 422 for semantic errors (`NO_SOURCES_SELECTED`, `SOURCE_NOT_ENABLED`, `SOURCE_NOT_AVAILABLE`); 409 `IDEMPOTENCY_CONFLICT`; 400 `TENANT_REQUIRED`; 403 `TENANT_NOT_ALLOWED`.
- **Pagination**: chassis `PageCriteria`/`PageResponse` (external package `FvIntegrityAi.Chassis` 0.1.1): `{content, page{number,size,totalElements,totalPages,first,last,hasNext,hasPrevious}}`.
- **CORS**: configured origins (empty by default), any method/header; exposes `Location`, `Idempotency-Replayed`, `api-supported-versions`.
- **Idempotency**: only `POST /screenings`; unique index `ux_screening_requests_idempotency (tenant_id, application_id, idempotency_key)`; request hash covers normalized sources and `Refresh`; different body → 409; races resolved via unique violation then replay.
- **Async model**: POST enqueues (outbox → Kafka); results come by polling or by the `screening.completed` webhook.
- **Non-HTTP contracts**: Kafka `radar.search.requested.{profile}`, `radar.search.completed`, `radar.search.failed` (`Radar.Contracts`); outgoing webhook `screening.completed`.

## 3. Current-to-proposed endpoint mapping

Paths are already English, plural, kebab-case and noun-based, so few renames are needed. Every change is **additive first** (new path alongside the old one; see §8).

| Current | Proposed | Type | Rationale |
| --- | --- | --- | --- |
| `/screenings`, `/screenings/{id}`, `/results` | keep | — | conform |
| `POST /screenings/{id}/cancel` | keep in v1; for v2 evaluate `POST /screenings/{id}/cancellation` (noun) | Optional | action verb (API-021) |
| `GET /admin/executions` | `GET /admin/screenings` (old path kept as alias) | Rename | resource is a screening, not an "execution" (API-017) |
| `GET /me/projects` | `GET /me/applications` (old path alias) | Rename | one vocabulary: application (API-017) |
| `POST /admin/users` `Location` | add `GET /admin/users/{id}` | Add | `Location` currently 404 (API-008) |
| `GET /admin/sources`, `/admin/users` | same path, paged `PageResponse` | Behaviour change | consistency (API-010); gate with `?page` (absent = legacy array during transition) |
| `PUT /tenant/sources`, `PUT …/tenants`, `PUT …/sources` | keep | — | full-replace PUT is correct |
| `PATCH` admin resources | keep; add `ETag`/`If-Match` | Additive | API-015 |
| *(none)* | `GET /admin/webhook-deliveries`, `GET …/{id}`, `POST …/{id}/redeliver` | New | only if justified by the reliability requirement (API-004) |
| links in `Screening`/webhook | version-agnostic builder; absolute URL option | Refactor | API-009 / API-005 |

## 4. REST API naming and design standard (proposed)

Base: Microsoft REST API Guidelines, RFC 9110, RFC 9457, OpenAPI 3.x, OWASP Webhook Security Cheat Sheet. Review at [Pendiente] business sign-off.

1. **Resources**: plural English nouns, kebab-case, no verbs. Actions that are not CRUD use a sub-resource noun (`/cancellation`). One term per concept (application, tenant, source, screening); no synonyms in paths, DTOs or UI.
2. **JSON**: camelCase, enums as strings, ISO-8601 UTC timestamps, nullable fields explicit, no field removed within a major version.
3. **Language**: all contract text in English (OpenAPI summaries, `title`/`detail`, `errorMessage`, step labels). Localization, if needed, is client-side keyed by `code`. This implements Compatibility AC4 (single language).
4. **Methods**: GET safe, PUT full replace, PATCH partial (JSON Merge Patch, RFC 7396, `null` = clear, absent = keep), POST create/action, DELETE idempotent. `201 + Location` that resolves with a GET.
5. **Collections**: every list is paged with `PageResponse`; document the 0-based `page` and `size` limits; filters by field name; sort `sortBy`/`sortDirection`. Maximum page size documented in OpenAPI.
6. **Errors**: RFC 9457 with stable `type` URI, `code`, `traceId`, `errors[]` aggregating ALL field errors. 4xx for client errors, 422 semantic, 429 with `Retry-After`.
7. **Concurrency**: `ETag`/`If-Match` on mutable admin resources; `Idempotency-Key` (documented, UUID, retention window [Pendiente]) on every non-idempotent POST.
8. **Versioning**: major in URL segment; additive changes only within a major; `Deprecation` and `Sunset` headers (RFC 9745 / RFC 8594) on retired routes; generated links never hard-code the version.
9. **Contract**: committed OpenAPI document, diffed in CI; consumer contract tests (see §8).
10. **Events/webhooks**: `type` + `version` in the payload, stable envelope `{id, type, version, occurredAt, tenant, data}`, signature with key id, absolute links.

## 5. Cross-service contract assessment

| Boundary | Contract source | Verdict |
| --- | --- | --- |
| Radar API ↔ web portal | OpenAPI generated at runtime; TS models hand-written (`radar.models.ts`) | **Drifted**: `Screening` lacks `links`; `SourceResult` lacks `payload`/`payloadSchemaVersion`; `ScreeningSummary.subjectName` is non-null in TS but nullable in C#; `SourceAdmin` partial; `createApplication` sends only code and name. `adminList` requests `size=100` only and ignores further pages; list parsing accepts both an array and `{content}` (implicit contract drift). The portal reads only `detail`/`title` of problems, never `code` (API-013, API-010, API-026). |
| Radar API ↔ external consumers (iHub, iHub AI, Integrity+) | REST + webhook | Not verifiable here (repositories not available). No OpenAPI artifact is committed, so consumers cannot generate clients or detect breaking changes (API-012). |
| API ↔ .NET workers (Kafka) | Shared project `Radar.Contracts` | Good: single compile-time source, `ContractJson` central serializer. Strict `SchemaVersion == Current` check (API-014). |
| API ↔ Python worker (Kafka) | Hand-written `contracts.py`; README says JSON Schemas are "Segunda etapa" | **Drifted**: `Finding` lacks `criterion`, `involvement`, `amount`; ignores `riskTaxonomy`, `screeningRequestId`; `parse_request` defaults `schemaVersion` to 1 when absent; timestamps via `isoformat()`. No schema validation either side (API-013). The Python worker is not built or deployed (inventory lead 1) while INTERPOL is a Python source (API-022). |
| Kafka headers | `event-id`, `event-type` (`radar.search.*.v1`), `traceparent` | Written by both publishers; `event-type` is never validated by consumers; version is therefore carried twice (body `schemaVersion` + header suffix) and only the body is enforced. No `correlationId` in the body; trace context only via `traceparent`. |
| Webhook payload | `WebhookEvents.cs` | See §7. |
| Source `payload` | `JsonElement` + `PayloadSchemaVersion` per source | Opaque; schemas are neither documented in OpenAPI nor published (API-025). |

Strengths: transactional outbox for Kafka and webhooks, idempotent ingestion (late/duplicate messages ignored), `event-id = messageId`, stable keying by `searchId`, tenant carried through the pipeline.

## 6. Breaking change and consumer impact analysis

| Change | Consumers affected | Breaking? | Mitigation |
| --- | --- | --- | --- |
| Translate error `detail`/OpenAPI text to English | Any client matching Spanish text; web portal shows `detail` to users | Behavioural for string matchers; `code` unchanged | Announce; keep `code` as the stable key; the portal needs its own localized messages |
| Paginate `admin/sources`, `admin/users` | Web portal (tolerates both), external admin scripts [unknown] | Yes for array consumers | Opt-in `?page` first; then flip with `Sunset` |
| Rename `executions` → `screenings`, `projects` → `applications` | Web portal only (known) | Not if aliased | Alias + `Deprecation` |
| Add `version` to webhook payload; absolute links | Webhook receivers (unknown, none identified) | Additive | Add fields; keep relative links for one period |
| Webhook secret rotation with `kid` | Receivers verifying `X-Radar-Signature` | Additive if old header stays | Send two signatures during overlap |
| `schemaVersion` bump in Kafka | API, .NET worker, Python worker | **Yes**, hard break in a rolling deploy | Tolerant reader and n-1 support, deploy consumers first |
| Replace hard-coded `/api/v1` links with builder | Clients using `links`/`Location` | No | Same output for v1 |
| Add `ETag`/`If-Match` | PATCH/PUT clients | Only if `If-Match` is required | Optional at first |
| Rate limiting (429) | M2M callers | Behavioural | Publish limits, `Retry-After`, per-application quota |

Known consumers inspected: web portal only. External consumer impact is a **hypothesis** (§11).

## 7. Webhook readiness assessment

### 7.1 Outgoing (implemented)

Event: a single type, `screening.completed`. Envelope: `{id, type, occurredAt, tenant, data{screeningId, externalReference, status, summary, links{self, results}}}`. Headers: `X-Radar-Signature: sha256=<hex>` (HMAC-SHA256 over `"{timestamp}.{body}"`), `X-Radar-Timestamp`, `X-Radar-Event`, `X-Radar-Delivery`, `User-Agent: Radar-Webhooks/1.0`. The delivery row is created in the same DB transaction as the screening completion, including cancellation and expiry paths.

| OWASP / readiness item | Status | Evidence |
| --- | --- | --- |
| HMAC signature, constant-time compare | Met | `WebhookSigner` uses `FixedTimeEquals` |
| Timestamp in signed material (replay) | Partly: timestamp signed and regenerated each attempt; 5-minute tolerance exists only in the README sample, `Verify` does not check it | `WebhookSigner`, README |
| Stable event/delivery id for dedup | Met: `id` = delivery id, same across retries (`X-Radar-Delivery`) | `ScreeningCompletion`, `WebhookDispatcher` |
| Transactional enqueue (no lost event) | Met | `ScreeningCompletion.TryCompleteAsync` |
| Multi-instance-safe claim | Met: `UPDLOCK, READPAST` + lease `2*timeout+30s` | `WebhookDispatcher` |
| Redirects not followed | Met | `RadarApiConfiguration.cs:186-192` |
| HTTPS only (http only on loopback), no userinfo | Met | `WebhookUrls.IsAllowed` |
| SSRF: private/link-local/metadata IPs, DNS rebinding | **Not met** | API-001; README "Límites conocidos" acknowledges it |
| Secret per subscription, rotation with overlap, key id | **Not met**: one secret per application, resolved from config `Radar:Webhooks:Secrets:{ref}` | API-002 |
| Retry classification, jitter, `Retry-After`, circuit breaker | **Not met**: max 8 attempts, 5s doubling capped 1h, every non-2xx retried (including 400/401/403/404/410), no jitter | API-003 |
| Delivery log / replay / failed-delivery visibility | **Not met**: data only in `radar.webhook_deliveries`; `Failed` is terminal; response body not stored; no alert, no endpoint auto-disable | API-004 |
| Payload version, absolute links, event catalogue | **Not met**: no `version`; relative links; one event type; cancel/expiry mapped to `screening.completed` with `CompletedWithErrors` | API-005, API-006 |
| Multiple endpoints / event filter / per-tenant URL | **Not met**: one `webhookUrl` + one `webhookSecretRef` per application | API-005 |
| Test/ping event | **Not met** | API-004 |
| Head-of-line blocking | Risk: sequential delivery in a batch of 20, 10s timeout each | API-003 |

### 7.2 Incoming

There are no incoming webhook endpoints, so receiver-side controls (signature verification, timestamp window, dedup, 2xx only after durable storage, rate limit, body size limit) do not apply yet. This is acceptable: no inbound integration exists. When one is added, use §4.10 and the OWASP list as the checklist.

### 7.3 Verdict

The outgoing path is a solid transactional-outbox base (correct signature, dedup id, durable claim). It is **not production-ready for external receivers** until SSRF protection (API-001), retry classification (API-003) and delivery visibility (API-004) exist. Rotation (API-002) and payload versioning (API-005) are needed before the first contract is promised to a consumer.

## 8. API migration and compatibility strategy

1. **Freeze v1 as additive-only.** No removal or rename of fields, paths, enum values or error `code`s in v1.
2. **Publish the contract.** Generate the OpenAPI document at build time, commit it (`contracts/openapi/radar-v1.json`), and add a CI diff (e.g. oasdiff) that fails on breaking changes. Include the webhook payload and Kafka message schemas (`contracts/` JSON Schemas, already planned as "Segunda etapa"), and validate the C# and Python messages against them (JSON Schema validation package is already declared but unused).
3. **Contract tests.** Add provider tests with `Mvc.Testing` + Testcontainers (declared but unused) covering: idempotency replay/conflict, error shapes, pagination, webhook signature verification with a reference receiver, Kafka message round-trip C#↔Python. Integration tests must run in CI, not be excluded.
4. **Aliases, then deprecation.** Introduce renamed routes (§3) next to the old ones; mark old ones with `Deprecation` and `Sunset` headers. Deprecation period for v1 routes: *[Pendiente]* (Compatibility AC2).
5. **Messages.** Make consumers tolerant readers (accept `schemaVersion` in `[N-1, N]`, ignore unknown fields), validate `event-type`, and deploy consumers before producers when bumping.
6. **Webhooks.** Add `version` and absolute links, then multi-signature during rotation; never change the meaning of `screening.completed`; add new event types for new semantics.
7. **Language.** Translate contract text to English in one release; keep `code` as the machine key.
8. **Documentation.** Regenerate the README endpoint table from OpenAPI.

Suggested order: API-012 (safety net) → API-001/003/004 (webhook safety) → API-007/008/009/010 (low-risk fixes) → API-014/013 (message tolerance) → renames with aliases.

## 9. Quality attribute assessment

| Attribute | Assessment |
| --- | --- |
| Compatibility (interoperability) | Weak: no published contract, hand-written mirrors drift, Spanish text (AC4), strict message versioning, no deprecation policy |
| Reliability | Good base (outbox, idempotent ingestion, idempotency keys, per-source partial failure with 15-minute expiry); gaps in webhook retry policy, visibility and single-instance assumption for relay/maintenance |
| Security | Signature and HTTPS rules are good; SSRF, rotation, `/me/projects` disclosure and QA Development auth are open (cross-reference SEC) |
| Maintainability | Consistent controller conventions enforced by architecture tests; duplicated hand-written DTOs and hard-coded paths |
| Usability (API/DX) | Clear RFC 9457 errors with `code`; first-error-only validation, incomplete README, unpaginated lists, undocumented payload schemas |
| Efficiency | `results` returns all payloads in one unpaginated response; no `ETag`/304 or polling hints; no rate limits |

## 10. Findings

Summary: Critical 0 · High 5 · Medium 12 · Low 9 · Total 26.

---

### API-001 — Webhook URL validation permits SSRF to private networks and DNS rebinding
- **Type**: Confirmed defect
- **Severity**: High
- **Confidence**: High
- **Evidence**: `src/Radar.Api/Notifications/WebhookUrls.cs` allows `https` for any host and `http` only for loopback; it checks the URL string only (no IP classification, no DNS resolution at send time). README "Límites conocidos": "La URL del webhook no se valida contra IP privadas". Redirects are disabled (`RadarApiConfiguration.cs:186-192`), which helps but does not close the gap.
- **Impact**: Anyone able to register or edit an application (`ManageTenants`) can make the API server call internal addresses (cloud metadata, internal services) with a signed POST. The inventory mentions SSRF policy unit tests, but the policy only covers scheme and loopback.
- **Affected quality attributes**: Security, Reliability
- **Recommendation**: Resolve DNS at connect time (`SocketsHttpHandler.ConnectCallback`) and reject loopback, private, link-local, CGNAT, multicast and metadata ranges for IPv4 and IPv6 (including IPv4-mapped); validate on both registration and delivery; optional allow-list of host suffixes.
- **Estimated effort**: M
- **Acceptance criteria**: A webhook URL resolving to 10/8, 172.16/12, 192.168/16, 169.254/16, ::1, fc00::/7 or fe80::/10 is rejected at registration and at delivery; a rebinding test (hostname that resolves public then private) is blocked; tests are in CI.
- **Related findings**: API-004; cross-reference SEC.

### API-002 — No webhook secret rotation or key identifier
- **Type**: Potential risk
- **Severity**: Medium
- **Confidence**: High
- **Evidence**: One `webhook_secret_ref` column per application (`src/Radar.Api/Resources/Db/Migration/V20261201000000__initial_schema.sql:23-24`); the value is a single entry of `Dictionary<string,string> Secrets` (`src/Radar.Api/Notifications/WebhookOptions.cs:25-28`) looked up once per delivery (`src/Radar.Api/Notifications/WebhookDispatcher.cs:112-114`). `WebhookSigner.Sign` produces one `sha256=<hex>` value with no key id (`src/Radar.Api/Notifications/WebhookSigner.cs:14-35`). A missing secret returns `DeliveryOutcome.Retry`, not Abandon (`WebhookDispatcher.cs:112-117`).
- **Impact**: Rotation requires an atomic change on both sides, so in-flight deliveries fail verification or are retried until Failed.
- **Affected quality attributes**: Security, Reliability, Compatibility
- **Recommendation**: Support two active secrets (current/next) and sign with both (`X-Radar-Signature: v1=…,v1=…` with `kid`) during an overlap window; document the rotation procedure.
- **Estimated effort**: M
- **Acceptance criteria**: A receiver verifying either old or new secret accepts deliveries during overlap; rotation runbook exists; a test covers the dual-signature header.
- **Related findings**: API-005

### API-003 — Webhook retry policy is undifferentiated and can block other deliveries
- **Type**: Confirmed defect
- **Severity**: Medium
- **Confidence**: High
- **Evidence**: Max 8 attempts, batch 20, timeout 10 s (`src/Radar.Api/Notifications/WebhookOptions.cs:16-22`); backoff is 5 s doubled and capped at 1 h with no random component (`src/Radar.Api/Notifications/WebhookSigner.cs:20-21,57-62`). Any non-success status becomes `DeliveryOutcome.Retry` regardless of code (`src/Radar.Api/Notifications/WebhookDispatcher.cs:139-141`), the response headers are never read for `Retry-After` (absence: searched `src/**/*.cs` for `RetryAfter|Retry-After`; the only hits are in `Radar.Sources` and are unrelated to webhooks). Deliveries of a claimed batch are awaited one after another (`WebhookDispatcher.cs:89-93`). No circuit breaker (absence: `WebhookDispatcher.cs:1-230` has no per-endpoint state).
- **Impact**: A dead or slow receiver wastes attempts and delays others by up to 10s per delivery; synchronized retries after an outage; permanent errors retried for ~2 hours.
- **Affected quality attributes**: Reliability, Efficiency
- **Recommendation**: Classify results (2xx success; 410/404/401/403/400 permanent or slow-path; 408/429/5xx/timeouts retry honouring `Retry-After`); add jitter; deliver concurrently with per-endpoint limits; circuit-break failing endpoints.
- **Estimated effort**: M
- **Acceptance criteria**: Unit tests show 410 is not retried 8 times, 429 with `Retry-After` is honoured, jitter is applied, one slow receiver does not delay deliveries to others beyond a bounded time.
- **Related findings**: API-004

### API-004 — No way to inspect, replay or alert on failed webhook deliveries
- **Type**: Potential risk
- **Severity**: Medium
- **Confidence**: High
- **Evidence**: After attempts are exhausted the delivery is marked `Failed` and is not claimed again, since only `status = N'Pending'` rows are claimed (`src/Radar.Api/Notifications/WebhookDispatcher.cs:71-74,176-178`; status set in `src/Radar.Api/Resources/Db/Migration/V20261201000000__initial_schema.sql:290`). Only `last_status_code` and `last_error` are stored (`V20261201000000__initial_schema.sql:284-285`); the error text is Spanish (`WebhookDispatcher.cs:141,145,149`). No controller exposes deliveries (absence: the controller route list in `src/Radar.Api/**/*Controller.cs`, see §2, has no webhook resource) and the README sends operators to the table (`README.md:540`). No ping event, alert or endpoint disabling (absence: searched `src/Radar.Api/Notifications/*.cs`, no such code). The dispatcher can be switched off, leaving deliveries Pending (`src/Radar.Api/Notifications/WebhookOptions.cs:9-10`).
- **Impact**: A consumer outage longer than the retry window loses notifications permanently from the consumer's point of view (they can still poll); support needs DB access.
- **Affected quality attributes**: Reliability, Usability, Maintainability
- **Recommendation**: Add read-only admin endpoints for deliveries and a `redeliver` action; metrics/alert on Failed; a test-ping event; store a truncated response body.
- **Estimated effort**: M
- **Acceptance criteria**: An admin can list failed deliveries by application, replay one, and see status code and truncated body; an alert fires when the Failed count rises.
- **Related findings**: API-003, API-006

### API-005 — Webhook payload is unversioned, has only relative links and one fixed endpoint per application
- **Type**: Potential risk
- **Severity**: Medium
- **Confidence**: High
- **Evidence**: The envelope is `WebhookEvent(Id, Type, OccurredAt, Tenant, Data)` with no version field (`src/Radar.Api/Notifications/WebhookEvents.cs:17`); `Data` carries `ScreeningLinks` (`WebhookEvents.cs:25`) built by `ScreeningPaths.Links` (`src/Radar.Api/Screening/ScreeningCompletion.cs:79`) from relative `/api/v1/...` strings (`src/Radar.Api/Screening/ScreeningPaths.cs:6,8`). An application has one `webhook_url` and one `webhook_secret_ref` (`src/Radar.Api/Resources/Db/Migration/V20261201000000__initial_schema.sql:23-24`); there is no event filter or per-tenant URL column in that table definition (`V20261201000000__initial_schema.sql:23-28`).
- **Impact**: The first payload change becomes a breaking change for unknown receivers; receivers must know the Radar base URL; cannot subscribe selectively.
- **Affected quality attributes**: Compatibility, Maintainability
- **Recommendation**: Add `version`, an absolute `baseUrl` or absolute links, and design a subscriptions model *[Pendiente: only if more than one consumer requires it]*.
- **Estimated effort**: M
- **Acceptance criteria**: Payload includes `version`; links are absolute and resolvable; a JSON Schema for the payload is committed and validated in tests.
- **Related findings**: API-009, API-006

### API-006 — Only one event type; cancellation and expiry are indistinguishable
- **Type**: Recommendation
- **Severity**: Low
- **Confidence**: High
- **Evidence**: The only event type constant is `screening.completed` (`src/Radar.Api/Notifications/WebhookEvents.cs:40`). `ScreeningCompletion.TryCompleteAsync` (`src/Radar.Api/Screening/ScreeningCompletion.cs:15`) enqueues the delivery with that type (`ScreeningCompletion.cs:76,87`) and is also called from cancellation (`src/Radar.Api/Screening/ScreeningCancellation.cs:71`) and expiry (`src/Radar.Api/Screening/MaintenanceService.cs:153`); any failed or expired search yields `CompletedWithErrors` (`ScreeningCompletion.cs:99-100`).
- **Impact**: Receivers cannot tell a cancellation from a source failure without a follow-up GET.
- **Affected quality attributes**: Usability, Compatibility
- **Recommendation**: Include a `reason` in `data` (additive) and decide on separate event types *[Pendiente: consumer requirements]*.
- **Estimated effort**: S
- **Acceptance criteria**: Cancelled and expired screenings are distinguishable from the webhook payload alone; documented in OpenAPI/webhook docs.
- **Related findings**: API-005

### API-007 — API contract text is in Spanish (violates the single-language criterion)
- **Type**: Confirmed defect
- **Severity**: Medium
- **Confidence**: High
- **Evidence**: Spanish OpenAPI summaries/remarks (`ScreeningsController.cs:22-37`, DTO `<param>` docs such as `UserView.cs`, `ExecutionView.cs`), error `detail` text (`TenantRules.cs`: "El cliente '…' no existe o no está activo."; `RadarErrors`, `ScreeningInput`), `RadarHeadersContributor.cs:23-39`, OpenAPI description in `appsettings.json`; persisted and returned `errorMessage` ("Búsqueda cancelada por el usuario." in `ScreeningCancellation.cs`), search trace step labels and diagnostics (`SearchTrace.cs`), webhook `LastError`. Paths and JSON are English.
- **Impact**: Violates Compatibility AC4; inconsistent API for non-Spanish consumers; message text becomes a hidden contract (clients and the portal display it).
- **Affected quality attributes**: Compatibility, Usability, Maintainability
- **Recommendation**: Move all contract-facing text to English; keep `code` as the key; localize in clients; do not persist localized text (persist codes).
- **Estimated effort**: M
- **Acceptance criteria**: A scan of the generated OpenAPI document finds no Spanish text; error `detail` and `errorMessage` are English; the portal maps `code` to localized text.
- **Related findings**: API-026

### API-008 — `POST /admin/users` returns a `Location` that responds 404
- **Type**: Confirmed defect
- **Severity**: Low
- **Confidence**: High
- **Evidence**: `src/Radar.Api/Admin/AdminUsersController.cs:36` returns `Created($"/api/v1/admin/users/{user.Id}", user)`; the controller declares only `[HttpGet]` (line 18), `[HttpPost]` (line 28) and `[HttpPatch("{id:guid}")]` (line 45), so no GET by id exists.
- **Impact**: Clients that follow `Location` get 404; violates REST guidelines.
- **Affected quality attributes**: Usability, Compatibility
- **Recommendation**: Add `GET /admin/users/{id}` and build `Location` with `CreatedAtAction`.
- **Estimated effort**: S
- **Acceptance criteria**: Following `Location` after creation returns 200 with the `UserView`.
- **Related findings**: API-009

### API-009 — API version hard-coded in generated links
- **Type**: Potential risk
- **Severity**: Medium
- **Confidence**: High
- **Evidence**: Literal `/api/v1/...` strings in `src/Radar.Api/Screening/ScreeningPaths.cs:6,8,10` and `src/Radar.Api/Admin/AdminPaths.cs:6,8`, plus `src/Radar.Api/Admin/AdminUsersController.cs:36`. They feed `Location` (`src/Radar.Api/Screening/ScreeningsController.cs:60`, `src/Radar.Api/Admin/AdminApplicationsController.cs:60`, `src/Radar.Api/Admin/AdminTenantsController.cs:60`), `Screening.links` (`src/Radar.Api/Screening/ScreeningQueries.cs:106`), evidence `href` (`ScreeningQueries.cs:233`) and the webhook `links` (`src/Radar.Api/Screening/ScreeningCompletion.cs:79`).
- **Impact**: A v2 (or a path change) silently produces links that point to v1; webhook links persisted in `payload` cannot be corrected later.
- **Affected quality attributes**: Maintainability, Compatibility
- **Recommendation**: Build links with `LinkGenerator`/`IUrlHelper` using the requested version; for webhooks, use a configured public base URL.
- **Estimated effort**: S
- **Acceptance criteria**: No literal `/api/v1` remains in `src/`; a test asserts links for a simulated v2 route.
- **Related findings**: API-005, API-008

### API-010 — Unpaginated admin lists and silent truncation in the web client
- **Type**: Confirmed defect
- **Severity**: Medium
- **Confidence**: High
- **Evidence**: `GET /admin/sources` returns `IReadOnlyList<SourceAdminView>` (`src/Radar.Api/Admin/AdminSourcesController.cs:19-20`), `GET /admin/users` returns `IReadOnlyList<UserView>` (`src/Radar.Api/Admin/AdminUsersController.cs:19-20`), `GET /sources` returns `IReadOnlyList<SourceView>` (`src/Radar.Api/Catalog/SourcesController.cs:25-26`), while tenants, applications and executions return `PageResponse` (`AdminTenantsController.cs:24-28`, `AdminApplicationsController.cs:24-28`, `AdminExecutionsController.cs:26-35`). `web/src/app/core/api/radar-api.ts:119-123` accepts either shape; `adminList` requests `size=100` once and returns only that page (`radar-api.ts:176-179`, used at lines 101 and 105); the page-size maximum comes from the external chassis `PageCriteria` and was not verified in code.
- **Impact**: More than 100 tenants or applications are silently missing in the portal; inconsistent collection contract.
- **Affected quality attributes**: Usability, Efficiency, Compatibility
- **Recommendation**: Page all collections with `PageResponse`; make the client iterate over pages or use server-side search.
- **Estimated effort**: S
- **Acceptance criteria**: All list endpoints return `PageResponse`; the portal shows record 101+ in a test with 150 tenants.
- **Related findings**: API-012

### API-011 — `GET /me/projects` exposes all applications and tenants to any Radar role
- **Type**: Potential risk
- **Severity**: High
- **Confidence**: Medium (intent may be portal-only)
- **Evidence**: `src/Radar.Api/Admin/MeController.cs:38-41` exposes `GET projects` with policy `ReadCatalog`; the query at `MeController.cs:43-56` selects every active application joined to its tenants with no filter on the caller's application or tenant links (`where application.IsActive`, line 45) and returns them. No `[TenantScoped]` is applied (absence: searched `MeController.cs`, whose attributes are at lines 13, 20-21 and 38-40). Whether any caller other than the portal is intended is unknown (hence Medium confidence).
- **Impact**: A machine client with only `Screenings.Read` can enumerate other applications and clients (tenant names/codes), contradicting tenant isolation expectations.
- **Affected quality attributes**: Security, Compatibility
- **Recommendation**: Restrict to portal users (`PortalUserClaim`) or to the caller's linked tenants; rename to `/me/applications`.
- **Estimated effort**: S
- **Acceptance criteria**: A machine token without `Tenants.Manage` sees only its own application and linked tenants; test covers it.
- **Related findings**: API-017; cross-reference SEC.

### API-012 — No committed OpenAPI contract and no contract or integration tests
- **Type**: Confirmed defect
- **Severity**: High
- **Confidence**: High
- **Evidence**: OpenAPI is generated at runtime only (Asp.Versioning + chassis); no OpenAPI file or snapshot, no linter. `tests/` has unit tests (e.g. `ScreeningInputTests`) and architecture tests (`EndpointTests.cs:55` only checks routes/attributes). `Testcontainers.MsSql`, `Microsoft.AspNetCore.Mvc.Testing` and `JsonSchema.Net` are only declared as central package versions (`Directory.Packages.props:31,32,35`); no `*.csproj` references them (absence: searched all `*.csproj` for `Testcontainers|Mvc\.Testing|JsonSchema`, no match). README lists integration tests as pending (`README.md:823-825`), and CI runs `test-filter: Category!=Integration` (`.github/workflows/ci.yml:22`).
- **Impact**: Breaking changes can reach consumers undetected; idempotency, tenant isolation, outbox and webhooks are untested end to end. Compatibility AC1–3 cannot be demonstrated.
- **Affected quality attributes**: Compatibility, Reliability, Maintainability
- **Recommendation**: Implement §8 items 2–3; run integration tests in CI with Testcontainers (do not exclude them).
- **Estimated effort**: L
- **Acceptance criteria**: CI fails on an OpenAPI breaking diff; integration tests for idempotency, error shapes, pagination, webhook signing and Kafka round-trip run in CI.
- **Related findings**: API-013, API-014

### API-013 — Hand-written TypeScript and Python mirrors have drifted from the C# contracts
- **Type**: Confirmed defect
- **Severity**: Medium
- **Confidence**: High
- **Evidence**: TypeScript: `Screening` has no `links` (`web/src/app/entities/radar.models.ts:169-179` vs `ScreeningResponse.Links`, `src/Radar.Api/Screening/ScreeningContracts.cs:53`); `SourceResult` has no `payload`/`payloadSchemaVersion` (`radar.models.ts:208-217` vs `ScreeningContracts.cs:145-146`); `ScreeningSummary.subjectName` is `string` (`radar.models.ts:107`) while C# `ScreeningListItem.SubjectName` is `string?` (`ScreeningContracts.cs:92`); `createApplication` sends only `code` and `name` (`web/src/app/core/api/radar-api.ts:134-138`). Python: `Finding` has no `criterion`, `involvement` or `amount` (`workers/python/radar_worker/contracts.py:107-118`) while `FindingMessage` defines them (`src/Radar.Contracts/FindingMessage.cs:16,19,35`); `parse_request` never reads `screeningRequestId` or `riskTaxonomy` (`contracts.py:63-91`; C# fields at `src/Radar.Contracts/SearchRequestedMessage.cs:15,26`); `schemaVersion` defaults to 1 when absent (`contracts.py:70`). No JSON Schema exists (README announces them as pending: `README.md:823`; absence: no `contracts/` directory in the repository root).
- **Impact**: Fields silently dropped (Python findings lose data in Radar), possible null-handling bugs in the portal.
- **Affected quality attributes**: Compatibility, Maintainability, Reliability
- **Recommendation**: Generate TS types from OpenAPI and Python models from JSON Schema produced from `Radar.Contracts`; validate in CI.
- **Estimated effort**: M
- **Acceptance criteria**: A CI step regenerates both and fails on diff; a Python worker test validates its output against the C# schema.
- **Related findings**: API-012, API-022

### API-014 — Kafka `schemaVersion` is checked by strict equality and `event-type` is never validated
- **Type**: Potential risk
- **Severity**: Medium
- **Confidence**: High
- **Evidence**: `SearchRequestConsumer.cs:43`, `SearchResultsConsumer` (completed/failed) compare `SchemaVersion == Current`; Python `parse_request` accepts a missing version; `event-type: radar.search.*.v1` header is written by publishers but ignored by consumers.
- **Impact**: Any version bump is a hard break during rolling deploys (messages rejected or dropped); two version signals can disagree.
- **Affected quality attributes**: Compatibility, Reliability
- **Recommendation**: Tolerant reader with N-1 support, unknown fields ignored, single source of truth for the version, a dead-letter path for unsupported versions.
- **Estimated effort**: M
- **Acceptance criteria**: Test sends v(N-1) and v(N) messages to consumers and both are processed; unsupported versions go to a DLQ with a metric.
- **Related findings**: API-012, API-013

### API-015 — No optimistic concurrency on admin mutations
- **Type**: Potential risk
- **Severity**: Medium
- **Confidence**: Medium
- **Evidence**: Mutating admin endpoints are `PATCH`/`PUT` at `src/Radar.Api/Admin/AdminApplicationsController.cs:70,86,108`, `AdminTenantsController.cs:69`, `AdminSourcesController.cs:34` and `AdminUsersController.cs:45`; the PATCH contract is "a field that does not come keeps its value" (`src/Radar.Api/Admin/AdminContracts.cs:62`), with no version token. Absence: searched `src/**/*.cs` for `ETag|If-Match|IfMatch|RowVersion` and found no match in `Radar.Api`. The two PUT endpoints replace whole collections (README `:347-348`).
- **Impact**: Concurrent admins overwrite each other (last writer wins), e.g. a source selection.
- **Affected quality attributes**: Reliability, Usability
- **Recommendation**: Add `rowversion` and `ETag`/`If-Match` (428/412).
- **Estimated effort**: M
- **Acceptance criteria**: A stale `If-Match` returns 412; tests cover PATCH and PUT.
- **Related findings**: API-024

### API-016 — Idempotency scope is narrow and key policy is undocumented
- **Type**: Recommendation
- **Severity**: Low
- **Confidence**: Medium
- **Evidence**: The header is read only in `src/Radar.Api/Screening/ScreeningsController.cs:19,49` (absence: searched `src/Radar.Api/**/*Controller.cs` for `IdempotencyKeyHeader`, only those two hits). Validation is a length check of 100 (`src/Radar.Api/Screening/ScreeningInput.cs:24,81-83`) with no format check; lookup and conflict are at `src/Radar.Api/Screening/ScreeningService.cs:161-179`, the race at `ScreeningService.cs:41`; uniqueness is the index `src/Radar.Api/Resources/Db/Migration/V20261201000000__initial_schema.sql:142-143`. Retention: no purge of keys (absence: the maintenance purge only deletes outbox messages, `src/Radar.Api/Screening/MaintenanceService.cs:163-168`, and a search of `appsettings*.json` for an idempotency retention setting found none); this absence is inferred from those searches, so Confidence is Medium.
- **Impact**: Keys live as long as the screening; clients lack guidance on format, lifetime and replay semantics; other POSTs (`cancel` is naturally idempotent) are fine.
- **Affected quality attributes**: Usability, Reliability
- **Recommendation**: Document header (format UUID, retention *[Pendiente]*, 409/200 replay behaviour) in OpenAPI; validate format.
- **Estimated effort**: S
- **Acceptance criteria**: OpenAPI documents the header; invalid format returns 400 with a field error.
- **Related findings**: API-020

### API-017 — Vocabulary drift across the API
- **Type**: Recommendation
- **Severity**: Low
- **Confidence**: High
- **Evidence**: "application" in `src/Radar.Api/Admin/AdminApplicationsController.cs:11` (which also calls it "channels") and `src/Radar.Api/Infrastructure/Persistence/CatalogEntities.cs:21` ("channel"); "project" in `src/Radar.Api/Admin/ProjectView.cs:4-7`, `MeController.cs:38` (`projects`), `src/Radar.Api/Tenancy/RequestContextFilter.cs:45` ("Indica el proyecto con el header X-Radar-Application.") and `web/src/app/entities/auth.models.ts:15` (`PortalProject`); "canal/cliente" in `README.md:20`. `GET /admin/executions` returns screenings (`src/Radar.Api/Admin/ExecutionView.cs:7`, summary "A row of the history of executions").
- **Impact**: Confusing for consumers; hampers a consistent standard (§4.1).
- **Affected quality attributes**: Usability, Maintainability
- **Recommendation**: Adopt the single vocabulary and renames in §3 with aliases.
- **Estimated effort**: S
- **Acceptance criteria**: Glossary published; the old paths are aliases that emit `Deprecation`.
- **Related findings**: API-011

### API-018 — README endpoint table is incomplete
- **Type**: Confirmed defect
- **Severity**: Low
- **Confidence**: High
- **Evidence**: `README.md:328-350` omits `POST /screenings/{id}/cancel`, `DELETE /admin/sources/{code}`, `/me`, `/me/projects`, `/admin/users`, `/admin/executions`.
- **Impact**: Stale documentation of the contract.
- **Affected quality attributes**: Usability, Maintainability
- **Recommendation**: Generate the table from OpenAPI or link to the committed spec.
- **Estimated effort**: S
- **Acceptance criteria**: Every route in OpenAPI appears in the docs; CI verifies it.
- **Related findings**: API-012

### API-019 — No rate limiting or `Retry-After` on the API
- **Type**: Potential risk
- **Severity**: Medium
- **Confidence**: Medium
- **Evidence**: Absence: searched `src/**/*.cs` for `RateLimit|RetryAfter|Retry-After` and found hits only in `Radar.Sources` (`src/Radar.Sources/SourceHttp.cs:83-94`, `src/Radar.Sources/Classification/FoundryRiskClassifier.cs:74,545`), which concern outbound calls to sources; none in `Radar.Api`, and `src/Radar.Api/appsettings*.json` has no `RateLimit` setting. The pipeline registers no limiter (`src/Radar.Api/RadarApiConfiguration.cs`, service registration lines 95-210 contain no rate limiter). `POST /screenings` enqueues outbound work (`src/Radar.Api/Screening/ScreeningsController.cs:38-60`). A limiter registered in the external chassis cannot be excluded, so Confidence is Medium.
- **Impact**: A misbehaving client can flood sources and queues (cost, scraping bans); no 429 contract.
- **Affected quality attributes**: Reliability, Security, Efficiency
- **Recommendation**: Per-application and per-tenant limits; 429 + `Retry-After`; documented quotas *[Pendiente]*.
- **Estimated effort**: M
- **Acceptance criteria**: Exceeding the quota returns 429 with `Retry-After`; tested.
- **Related findings**: API-025

### API-020 — Validation reports only the first invalid field
- **Type**: Recommendation
- **Severity**: Low
- **Confidence**: High
- **Evidence**: `ScreeningInput.From` (`src/Radar.Api/Screening/ScreeningInput.cs:34-83`) throws via `CommonExceptions.InvalidField` at the first invalid field (for example `ScreeningInput.cs:83`); the unit test is named `names_the_first_invalid_field` (`tests/Radar.UnitTests/Screening/ScreeningInputTests.cs:63`). The `errors` map is built only for model-binding failures (`src/Radar.Api/Infrastructure/Validation/InvalidRequestResponse.cs:26-34`).
- **Impact**: Clients fix errors one request at a time.
- **Affected quality attributes**: Usability
- **Recommendation**: Aggregate all field errors into the `errors` extension.
- **Estimated effort**: S
- **Acceptance criteria**: A request with three invalid fields returns three entries in `errors`.
- **Related findings**: API-016

### API-021 — Action verb `/cancel` as a path segment
- **Type**: Recommendation
- **Severity**: Low
- **Confidence**: High
- **Evidence**: `[HttpPost("{id:guid}/cancel")]` at `src/Radar.Api/Screening/ScreeningsController.cs:97`, `CancelAsync` returning the screening at lines 101-104; the summary describes it as idempotent (lines 92-93: "Si el screening ya había terminado, no cambia nada").
- **Impact**: Minor deviation from noun-based resources; acceptable and common.
- **Affected quality attributes**: Maintainability
- **Recommendation**: Keep in v1; consider `/cancellation` in a future major.
- **Estimated effort**: S
- **Acceptance criteria**: Decision recorded in the API standard.
- **Related findings**: API-017

### API-022 — Python Kafka contract has no deployed consumer
- **Type**: Potential risk
- **Severity**: High
- **Confidence**: Medium
- **Evidence**: The CD publishes and deploys three components only: api, worker, web (`.github/workflows/cd.yml:3,43-49,69`); no Python image or build step appears in `.github/workflows/*.yml` (absence: searched for `python` there; the only matches are dependabot/docker lines in other files, none for `workers/python`). The README says the Python worker belongs to the second stage (`README.md:75,426,650`). `SearchTrace.Diagnose` tells the operator that "el worker Python no está conectado" (`src/Radar.Api/Screening/SearchTrace.cs:55`). Topic `radar.search.requested.python` is built in `SearchTrace.cs:52`. That INTERPOL is a Python-profile source comes from the coordinator inventory (`00-inventory.md`) and was not re-verified in the seed migration, hence Medium confidence.
- **Impact**: Searches for Python-profile sources wait until they expire (15 min, `SearchTimeoutMinutes`) and produce `CompletedWithErrors`; the cross-service contract is untested in practice.
- **Affected quality attributes**: Reliability, Compatibility
- **Recommendation**: Decide whether to deploy it or disable the sources; add a contract test (API-013).
- **Estimated effort**: M
- **Acceptance criteria**: Either a Python worker image is deployed with a health check, or Python sources are flagged unavailable (`SOURCE_NOT_AVAILABLE`) at screening creation.
- **Related findings**: API-013; cross-reference ARCH.

### API-023 — QA runs with Development authentication (all roles for anyone)
- **Type**: Confirmed defect
- **Severity**: High
- **Confidence**: High
- **Evidence**: QA runs with `ASPNETCORE_ENVIRONMENT=Development` and "cualquiera que llegue a la API entra como `radar-dev-local` con todos los roles" (`README.md:811-813`). In Development the handler is registered (`src/Radar.Api/RadarApiConfiguration.cs:95-98`), falls back to `radar-dev-local` (`src/Radar.Api/Infrastructure/Security/DevelopmentAuthenticationHandler.cs:27,51`) and grants `RadarRoles.All` when `X-Radar-Roles` is empty (`DevelopmentAuthenticationHandler.cs:54-56`); README confirms it (`README.md:234-235,702`).
- **Impact**: The documented RBAC and tenant-isolation contract is not enforced in QA; API behaviour under Entra auth is untested.
- **Affected quality attributes**: Security, Compatibility
- **Recommendation**: Enable Entra in QA before external consumers integrate; require explicit roles even in Development.
- **Estimated effort**: M
- **Acceptance criteria**: QA rejects unauthenticated calls with 401; consumers' tokens map to application via `azp`.
- **Related findings**: API-011; cross-reference SEC.

### API-024 — PATCH semantics cannot distinguish `null` from absent
- **Type**: Potential risk
- **Severity**: Low
- **Confidence**: Medium
- **Evidence**: PATCH DTOs declare plain `string?` properties (`src/Radar.Api/Admin/AdminContracts.cs:66,69,72,75`) and state "a field that does not come keeps its value, and an empty text clears it" (`AdminContracts.cs:62,68,74`); the normalizers treat empty or whitespace as "none" (`src/Radar.Api/Admin/AdminRules.cs:58,71,90`). With `string?`, an absent property and an explicit `null` deserialize identically (language behaviour; no `JsonMergePatch` or tri-state type exists in `AdminContracts.cs:1-125`).
- **Impact**: Non-standard merge semantics (RFC 7396 expects `null` to clear); surprising for consumers.
- **Affected quality attributes**: Usability, Compatibility
- **Recommendation**: Use a tri-state wrapper or JSON Merge Patch; document the behaviour.
- **Estimated effort**: S
- **Acceptance criteria**: `null` clears a nullable field, absent keeps it, tested.
- **Related findings**: API-015

### API-025 — `GET /screenings/{id}/results` is unpaginated with opaque, undocumented payload schemas
- **Type**: Potential risk
- **Severity**: Medium
- **Confidence**: Medium
- **Evidence**: `GET {id}/results` is declared at `src/Radar.Api/Screening/ScreeningsController.cs:112-117` and returns `ScreeningResultsResponse` (`src/Radar.Api/Screening/ScreeningContracts.cs:107`) with per-source `ResultView` holding `PayloadSchemaVersion` and `JsonElement Payload` (`ScreeningContracts.cs:138-146`), findings (`:151`) and evidences (`:169`). `GetResultsAsync` loads everything with `ToListAsync` and no paging parameter (`src/Radar.Api/Screening/ScreeningQueries.cs:109-126,178,198-206`). No `ETag` or field selection (absence: searched `src/**/*.cs` for `ETag`, no hit). The payload schemas are not published (absence: no `contracts/` directory in the repository root).
- **Impact**: Large responses for many sources/findings; consumers cannot rely on typed payloads; payload changes by source are hidden breaking changes.
- **Affected quality attributes**: Compatibility, Efficiency
- **Recommendation**: Publish a JSON Schema per source payload version; add pagination or `include` options for findings/evidences; add `ETag`.
- **Estimated effort**: M
- **Acceptance criteria**: Payload schemas are published and validated in CI; large results are paged or selectable.
- **Related findings**: API-012, API-019

### API-026 — Problem-details `type`/`instance` and client use of `code` unverified
- **Type**: Hypothesis
- **Severity**: Low
- **Confidence**: Low
- **Evidence**: The portal reads only `detail` and `title` of an error body (`web/src/app/core/api/radar-api.ts:181-187`), never `code` or `errors`. The problem-details `type`/`instance`/`code` come from the external chassis (`using FvIntegrityAi.Chassis.Errors`, `src/Radar.Api/Infrastructure/Validation/InvalidRequestResponse.cs:1`; `ProblemDetailsFactory` at line 28) whose source was not available, so the shape of `type` and `instance` is a Hypothesis.
- **Impact**: If `type` is not a stable URI, consumers cannot branch on it; the portal shows localized text instead of mapping codes.
- **Affected quality attributes**: Compatibility, Usability
- **Recommendation**: Verify the chassis output; document the error catalogue in OpenAPI.
- **Estimated effort**: S
- **Acceptance criteria**: The error `code` catalogue is in OpenAPI and the portal maps by `code`.
- **Related findings**: API-007

---

## 11. Areas not inspected and limitations

- Nothing was executed: runtime OpenAPI document and Swagger UI not generated or compared with the README.
- The chassis package `FvIntegrityAi.Chassis` (0.1.1) is external: problem-details `type`/`instance`, correlation-id behaviour, pagination internals and chassis OpenAPI customization were not inspected.
- Consumers (iHub, iHub AI, Integrity+) and their repositories are external: their real use of the API, webhooks and expected SLAs are unknown. No receiver exists in this repository, so receiver-side webhook behaviour is untested.
- API behaviour under real Entra tokens was not examined (QA runs Development auth).
- Only the first ~140 lines of `OutboxRelay` were read; `MaintenanceService` was read only for outbox/webhook retention; `TenantSourcesService`, `TenantAdministration`, `UserAdministration`, `ExecutionAdministration`, `CatalogQueries` were not read in full.
- Scraper internals, evidence blob storage and database performance (indexes beyond the idempotency and webhook tables) were out of scope.
- Deployed infrastructure (nginx on the QA VM, Kafka configuration, topics and partitions) was not inspected; the nginx template in `web/` was.
- Webhook retention/purge of `webhook_deliveries` was not verified.
- Line numbers are approximate. Severity of API-011, API-022 and API-023 depends on the intended deployment model *[Pendiente]*.
