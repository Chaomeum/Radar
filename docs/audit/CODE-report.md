# CODE — Code Quality & Naming Audit

- **Auditor:** Code Quality & Naming Auditor (read-only). Repository `ey-org/fv-integrity-ai-radar-service`, branch `main`, HEAD `20705f1` (per `00-inventory.md`).
- **Method:** static reading of the repository plus `git grep` counts. Nothing was built, run, installed or measured (no coverage, no complexity tool). Counts below are `git grep` figures and are approximate.
- **Shared inventory not repeated.** Versions and structure are taken from `00-inventory.md`.

## 1. Code quality assessment

### 1.1 Versions, frameworks and tooling (verified)

| Area | Evidence |
| --- | --- |
| .NET 10 / C# with `Nullable`, `ImplicitUsings`, `TreatWarningsAsErrors`, XML docs; `CS1591` suppressed globally | `Directory.Build.props:3-8` |
| ASP.NET Core controllers (not minimal APIs), EF Core SqlServer, DbUp, Kafka (Confluent) | `src/Radar.Api/**/*Controller.cs`, `Directory.Packages.props:16-27` |
| Python ≥ 3.12, plain `confluent-kafka` consumer, no web framework (no FastAPI/Flask/Django found) | `workers/python/pyproject.toml:9-14`, `kafka_io.py:1-82` |
| Angular 22, `strict` TypeScript + `strictTemplates`, Prettier, Vitest; no ESLint | `web/tsconfig.json`, `web/package.json` scripts (`build`, `build:dev`, `test` only) |
| Style rules: `.editorconfig` (file-scoped namespaces, `I` prefix, `_camelCase` fields) as warnings → errors | `.editorconfig:21-48` |
| Architecture rules: 33 ArchUnitNET tests (one type per file with a 28-entry allow-list, XML summary on every type, etc.) | `tests/Radar.ArchitectureTests/Architecture/*.cs`, `FileLayoutKnown.txt` |
| Python: no ruff/flake8/black/mypy config; only 4 `# noqa` comments, so a linter is assumed but absent | `git ls-files` (no config), `workers/python/radar_worker/kafka_io.py:84`, `executor.py:50,69` |

### 1.2 Overall assessment

Strengths (confirmed):

- C# is consistent and idiomatic: file-scoped namespaces, async methods end in `Async`, `CancellationToken` flows through, `TimeProvider` is injected (no `DateTime.Now` in `src`), source-generated `[LoggerMessage]`, primary constructors, and catch blocks filtered on `OperationCanceledException`.
- Nullability is respected; `!` appears mostly after EF `Include` or a prior check, with no `#pragma warning disable` or `SuppressMessage`.
- No `async void`, `.Result` or `.Wait()` in `src`. The `Task.Run` calls in `SearchResultsConsumer.cs:51-52` and `SearchRequestConsumer.cs:69` are deliberate, to host blocking consume loops.
- Dependency injection is used throughout; the only manual `new HttpClient` is `SmvScraper.cs:24-25`, for a per-call cookie session.
- Architecture conventions are enforced by tests, which is stronger than most repositories of this size.
- Python code is small (about 650 lines), typed with `from __future__ import annotations`, and has a clear `Scraper`/`SourceRegistry` extension point.

Weaknesses (details in the findings): the core orchestration is untested (CODE-002); there are no integration tests (CODE-003); Python and web have almost no quality gates (CODE-001, CODE-019); the language mix is large (CODE-004/005); domain vocabulary drifts (CODE-006); some long methods and duplicated helpers (CODE-008/009).

### 1.3 Naming convention violations

Measured against Microsoft C# identifier naming conventions and PEP 8. The identifier language rule (English) comes from the audit's mandatory rules.

| # | Violation | Evidence | Finding |
| --- | --- | --- | --- |
| 1 | Spanish identifiers: `Constancia(...)` (method in at least 3 scrapers), `PoderJudicialScraper` (class) | `AdverseMediaScraper.cs:468`, `SecopScraper.cs:113`, `SocrataScraper.cs:121`, `workers/python/radar_worker/sources/pj.py:11` | CODE-007 |
| 2 | Same concept under several English names (tenant/client, application/channel/project, screening/search/source search) | see section 2 | CODE-006 |
| 3 | `SearchView.Source` carries a source code, while messages use `SourceCode` and descriptors use `Code` | `src/Radar.Api/Screening/ScreeningContracts.cs:62-64`; `SearchCompletedMessage.cs:14`; `SourceDescriptor.cs:8` | CODE-006 |
| 4 | Public contract values in Spanish prose (`SearchStep.Name` = "Planificada", "Encolada"…) | `src/Radar.Api/Screening/SearchTrace.cs:65-111` | CODE-005 |
| 5 | Public enums/DTOs live in a persistence namespace | `Statuses.cs:1-70` is `Radar.Api.Infrastructure.Persistence`, imported by `ScreeningContracts.cs:2` | CODE-014 |
| 6 | Python: `kind: str` literals (`"completed"`/`"failed"`) instead of an enum; `_partition_of` has no types | `workers/python/radar_worker/executor.py:33,39`; `kafka_io.py:79-82` | CODE-012 |

Compliant: C# private fields, interfaces (`I` prefix, rule enforced), `Async` suffix on every task-returning method found (the grep for non-`Async` task methods returned nothing), Python `snake_case`/`UPPER_CASE` constants/`PascalCase` classes, Angular classes with `Page`/`Service` suffix. Python does not use a `Protocol`-style interface; `Scraper(ABC)` is acceptable and C# conventions must not be forced on it.

## 2. Proposed domain glossary

Proposed canonical English term (code, API, docs, logs). Persisted names and public contracts keep their current spelling until a versioned change.

| Canonical term | Definition | Use / avoid | Current variants (evidence) |
| --- | --- | --- | --- |
| **Tenant** | The EY client that owns the data and chooses sources (ADR 0001). | Code/API: `Tenant`. UI text may show "Cliente". Avoid `Client` in identifiers: it collides with HTTP/Entra "client id". | `Tenant` (≈325 uses) vs `Client` in XML docs (`AdminContracts.cs:6,16,26,104`) |
| **Application** | A system that calls Radar, identified by its Entra client id (`entra_app_id`). | Use `Application`. Do not use `Channel` or `Project` as synonyms. | `Application` (≈211) vs "channel" (`CatalogEntities.cs:21`, `AdminApplicationsController.cs:11`) vs `Project` (`MeController.cs:38` route `me/projects`, `ProjectView.cs`, `ProjectTenantView.cs`) |
| **Screening** | The whole request about one subject across sources (`screening_requests`). | `Screening` for the aggregate. | `ScreeningRequest` (entity) vs `ScreeningResponse` vs `ScreeningId` |
| **Source search** | One subject queried in one source (`source_searches`). | `SourceSearch` in persistence; `Search` is acceptable inside the Execution/Messaging context. Do not use "query" for it (`SourceQuery` is the scraper input). | `SourceSearch` (≈43), `Search*` (≈413), `SearchView` for the same thing |
| **Source** | A third-party list or registry in the catalog, identified by `Code`. | `Source` + `SourceCode` for the code. | `Source`, `Code`, `SourceCode`, `Provider` (≈159; used for Entra/other meanings, confirm) |
| **Subject** | The person or company being screened. | `Subject`; `SubjectType` = `Person` / `Company`. | consistent |
| **Finding** | A normalized fact found in a source, with severity and risk category. | `Finding`. Do not use `Hit`/`Match` for the entity (`Match` is for scoring/`MatchCount`). | `Finding` (≈139), `Match` (≈247, mixed uses) |
| **Match** | A candidate name correspondence with a similarity score. | Scoring only (`MatchedName`, `Score`). | consistent in `Matching` |
| **Evidence** | A stored artefact (HTML/PDF) that supports a result, kept in Blob. | `Evidence`. Spanish "Constancia" is a UI label, not an identifier. | `Evidence`, `Constancia` |
| **Risk category / Severity / Risk level** | Category of the Mapeo de Riesgos; severity of a finding; highest severity of a subject. | `RiskCategory`, `Severity`, `RiskLevel`. | consistent |
| **Execution profile** | Worker family: `Http`, `Browser`, `Python`. | `ExecutionProfile`. | consistent |
| **Browser channel** (homonym) | The Playwright browser channel (`msedge`). | Name it `BrowserChannel`; it is unrelated to the application "channel". | `BrowserOptions.Channel` (`Browser/BrowserOptions.cs:12`) |

Rule: one concept, one English term; add Spanish equivalents only in UI strings and docs.

## 3. Rename mapping

No rename was applied. All rows are proposals; contract rows need versioning.

| Current identifier | Proposed identifier | Location | Rationale | Compatibility impact |
| --- | --- | --- | --- | --- |
| `Constancia(...)` (private method) | `BuildEvidenceReport(...)` | `AdverseMediaScraper.cs:468`, `SecopScraper.cs:113`, `SocrataScraper.cs:121`, and other scrapers found with the same name (to confirm with full grep) | Spanish identifier; the evidence report is the domain term "Evidence". | None (private). The report title text stays. |
| `PoderJudicialScraper` (Python class) | `PeruJudicialBranchScraper` | `workers/python/radar_worker/sources/pj.py:11`, `registry.py:21` | Spanish identifier. | None outside the worker; `source_code = "PJ"` is persisted and must not change. |
| `Text`/`String` JSON helpers (≥ 9 copies) | `JsonElementExtensions.GetTrimmedString` in `Radar.Sources` | `OsceScraper.cs:181`, `IndecopiScraper.cs:178`, `SocrataScraper.cs:160`, `SecopScraper.cs:150`, `FbiScraper.cs:150`, `IdbScraper.cs:65`, `CslFeed.cs:109`, `FrListParser.cs:60`, `FoundryRiskClassifier.cs:502` | Duplication (CODE-008). | None (internal). |
| `SearchView.Source` | `SearchView.SourceCode` | `ScreeningContracts.cs:62-64` | Same concept is `SourceCode` in messages. | **Breaking JSON**. Do only in `/api/v2`, or add the new property and deprecate the old one. |
| `SearchStep.Name` free text | stable `SearchStep.Code` (`planned`, `queued`, `published`, `executing`, `answered`) plus localized label in the portal | `SearchTrace.cs:65-111`, `ScreeningContracts.cs:78` | Contract values must not be Spanish prose (CODE-005). | Additive if `Code` is added next to `Name`; removing `Name` is breaking. |
| `ScreeningStatus`, `SearchStatus`, `WebhookStatus` namespace `Radar.Api.Infrastructure.Persistence` | `Radar.Api.Screening` (or a `Domain` namespace) | `Infrastructure/Persistence/Statuses.cs:1-70` | Public contracts should not depend on persistence (CODE-014). | None on JSON. Verify the EF string conversion by name before moving. |
| `BrowserOptions.Channel` | `BrowserOptions.BrowserChannel` | `Browser/BrowserOptions.cs:12` | Avoids homonym with application "channel". | Configuration key `Radar:Browser:Channel` changes; keep the key or bind both. |
| `ResultPublisher.publish(kind: str, …)` | `publish(kind: OutcomeKind, …)` with `OutcomeKind(StrEnum)` | `workers/python/radar_worker/kafka_io.py:34`, `executor.py:33` | Type safety instead of string literals. | None. |
| `_partition_of(msg)` | inline `TopicPartition(...)` with top-level import | `kafka_io.py:79-82` | Untyped helper with local import. | None. |
| "client" in XML docs of `Admin*` | "tenant" | `AdminContracts.cs:6,16,26,104` | Glossary. | None. |
| Portal routes `buscar`, `busquedas`, `fuentes` | Leave as is (user-facing URLs) | `web/src/app/app.routes.ts:4-47` | The portal is Spanish by product choice; only decide explicitly (CODE-004). | Changing breaks bookmarks. |

## 4. Proposed coding standards

1. **Language.** Identifiers, log messages, exception messages, XML docs and comments in English. User-visible text (portal, `detail` of problem responses) is either English with a stable `code`, or localized in one place (portal or a resource file). Decide and document it (CODE-004).
2. **C#.** Follow Microsoft identifier conventions and the existing `.editorconfig`. Add: `Async` suffix on every `Task` method; no `ConfigureAwait(false)` in `Radar.Api` and `Radar.Worker` (application code); keep it in libraries only if the team wants it (CODE-011); method ≤ 60 lines and cyclomatic complexity ≤ 15 as a starting point *[Pendiente: thresholds are not defined by business]*.
3. **Python.** PEP 8 / PEP 484, `snake_case`, `UPPER_CASE` constants, `StrEnum` for closed sets, full type hints in `radar_worker` (checked with mypy or pyright), ruff for lint and format, pinned dependencies with a lock file.
4. **TypeScript.** Keep strict flags; add ESLint with `@angular-eslint`; one component per file with templates and styles in separate files above ~150 lines.
5. **Domain.** Use the glossary of section 2 for all new code. New terms enter the glossary through a PR.
6. **Contracts.** No contract field, enum value or topic is renamed without a version bump; the Python mirror (`contracts.py`) changes in the same PR as the C# contract.
7. **Tests.** Every behaviour change in orchestration code (executor, ingestor, relay, dispatcher, maintenance) ships with a unit test; bug fixes ship with a regression test; integration tests run in CI using Testcontainers (never excluded from the pipeline).
8. **AI-generated code.** Same rules as human code; PR review checks naming against the glossary and tests for the changed behaviour.

## 5. Recommended linting and quality gates

| Gate | Tool / setting | Where | Notes |
| --- | --- | --- | --- |
| .NET analyzers | `<AnalysisLevel>latest-recommended</AnalysisLevel>`, `EnforceCodeStyleInBuild=true`; choose rules to promote (e.g. CA2007 off, CA1062/CA2016 on) | `Directory.Build.props` | Warnings are already errors, so introduce rules gradually with `.globalconfig` severities. |
| Format | `dotnet format --verify-no-changes` | CI | Not seen in this repo's workflows (reusable workflow content was not inspected). |
| Naming | Extend `.editorconfig` with rules for constants, public members, async suffix (`IDE1006`) | `.editorconfig` | Today only interface and private-field rules exist. |
| Coverage | `coverlet` is already referenced; publish a report and set a floor *[Pendiente]* | CI | Do not invent a number before business defines it. |
| Python lint/type | `ruff check`, `ruff format --check`, `mypy --strict` (or pyright) | new CI job for `workers/python` | None exists. |
| Python tests | `pytest` in CI | new CI job | Not in any workflow today (`git grep pytest -- .github` is empty). |
| Python supply chain | lock file (`uv`/`pip-tools`), Dependabot `pip` | `workers/python` | See `00-inventory.md` lead 3. |
| Web | ESLint (`@angular-eslint`), `prettier --check`, `ng test` | `web` | Only build and test scripts exist. |
| Domain vocabulary | An ArchUnitNET or text test that rejects banned terms (`Client` as a type name, Spanish identifier list) | `Radar.ArchitectureTests` | Fits the existing pattern. |
| Contract parity | A test that loads the C# message JSON and the Python `parse_request`/`completed_message` with the same fixtures | UnitTests + pytest | Replaces the current 3-assert name-score test as the only parity check. |
| Integration | Testcontainers.MsSql job (package already declared) | CI | CODE-003. |

## 6. Test coverage gaps and refactoring priorities

### 6.1 Current tests (measured by counting)

114 xUnit tests in 21 files, 33 architecture tests, 24 Vitest tests in 6 specs, 7 pytest tests. No coverage report is published, so coverage percentages are **not known**.

### 6.2 Gaps found (no test references the symbol, via `git grep -w <name> -- tests`)

| Component | Why it matters |
| --- | --- |
| `SearchExecutor` (only used as an assembly anchor in `Codebase.cs:16`) | Retries, timeout budget, concurrency limits, evidence failure path. |
| `SearchResultsIngestor`, `ScreeningService`, `ScreeningCancellation`, `MaintenanceService` (`ScreeningService` and `MaintenanceService` appear only in `FileLayoutKnown.txt`) | Idempotent create, status transitions, expiry, cache reuse, transactions. |
| `OutboxRelay`, `WebhookDispatcher`, `SearchRequestConsumer`/`SearchResultsConsumer` | At-least-once delivery, retries, HMAC dispatch. |
| `SafeWebFetcher`, `SourceHttp`, `HtmlTextExtractor`, `CachedValue` | Network boundary (`PublicAddressPolicy` is tested, the fetcher is not). |
| Scrapers `AdverseMediaScraper`, `SanctionsListScraper`, `SunatScraper`, `BingNewsRssParser` | Most scraper logic; parsers `ListParsersTests`, `SunatResultMapperTests` cover part. |
| `BlobEvidenceStore`, `Admin*` services and `AdminRules`, `RequestContextFilter`, `SearchTrace`, `NameNormalizer`, `NameSimilarity` | Admin validation, tenant resolution, diagnostics, matching core. |
| Python: Kafka loop, `InterpolScraper` parsing, `completed_message` shape | Only executor retry, name score, blob path and parse request are tested (`workers/python/tests/test_worker.py`). |
| Web: 6 specs for 12 page/service classes; no tests for users, sources, integration, executions, screenings pages | |

Edge cases not seen in tests: duplicate delivery of the same result, out-of-order completed/failed messages, cancellation during execution, evidence upload failure on retry, poison messages.

### 6.3 Refactoring priorities

1. Add unit tests with fakes (`ManualTimeProvider` already exists) for `SearchExecutor`, `SearchResultsIngestor`, `MaintenanceService` (CODE-002).
2. Create the integration project referenced by `InternalsVisibleTo` and run it in CI (CODE-003).
3. Wire Python tests and lint into CI before the Python source is deployed (CODE-001, CODE-012, CODE-013).
4. Extract shared JSON helpers and split the three long methods (CODE-008, CODE-009).
5. Decide the language policy and introduce stable codes in `SearchStep` (CODE-004, CODE-005).
6. Apply glossary and renames that are non-breaking (CODE-006, CODE-007, CODE-014).

## 7. Findings

### CODE-001 — Python worker has no CI, lint, type-check or dependency lock

| Field | Value |
| --- | --- |
| Type | Confirmed defect |
| Severity | Medium |
| Confidence | High |
| Evidence | No `pytest`, `ruff` or `mypy` in `.github/**` (`git grep` empty); no linter config in `workers/python`; `workers/python/pyproject.toml:10-18` lower-bound dependencies only; `workers/python/README.md:24` runs `pytest` manually; the worker image is not built in CD (`00-inventory.md` §8) |
| Impact | INTERPOL is an active `Python` source (`V20261201000700__interpol_source.sql:10`) and its code can regress or drift from the C# contract without any automated signal. |
| Affected quality attributes | Mantenibilidad, Fiabilidad |
| Recommendation | Add a CI job for `workers/python` running `pytest`, `ruff check`, `ruff format --check` and a type checker; pin dependencies with a lock file. |
| Estimated effort | S |
| Acceptance criteria | A PR that breaks a Python test, a lint rule or a type fails CI; dependencies resolve from a lock file. |
| Related findings | CODE-012, CODE-013; coordinator lead 3 |

### CODE-002 — The core orchestration code has no unit tests

| Field | Value |
| --- | --- |
| Type | Confirmed defect |
| Severity | High |
| Confidence | High |
| Evidence | `git grep -w` over `tests/` returns no usage of `SearchExecutor` (except `Codebase.cs:16` as assembly anchor), `SearchResultsIngestor`, `ScreeningCancellation`, `OutboxRelay`, `WebhookDispatcher`, `SafeWebFetcher`, `ApplicationAdministration`, `RequestContextFilter`; `ScreeningService` and `MaintenanceService` only appear in `FileLayoutKnown.txt`. Sources: `src/Radar.Execution/SearchExecutor.cs:30-164`, `src/Radar.Api/Results/SearchResultsIngestor.cs:46-165`, `src/Radar.Api/Screening/ScreeningService.cs:55-158` |
| Impact | The code that guarantees "no lost search", idempotency, expiry and retry is the least protected. A regression here is a business failure (lost or duplicated screenings), and AI-assisted changes have no safety net. |
| Affected quality attributes | Fiabilidad, Mantenibilidad |
| Recommendation | Add focused tests with fake time and fake stores for retry/timeout/budget (`SearchExecutor`), result ingestion (completed, failed, duplicate, out of order, mismatched source/result), expiry, cancellation and webhook retry. Start with regression cases for the documented rules. |
| Estimated effort | M |
| Acceptance criteria | Each listed class has tests for success, failure, retry and idempotent re-delivery; coverage of these namespaces is reported in CI. |
| Related findings | CODE-003, CODE-009 |

### CODE-003 — No integration tests exist; the integration plumbing is dangling

| Field | Value |
| --- | --- |
| Type | Confirmed defect |
| Severity | High |
| Confidence | High |
| Evidence | `src/Radar.Api/Radar.Api.csproj:34` `InternalsVisibleTo Radar.IntegrationTests` (no such project in `Radar.slnx`); `.github/workflows/ci.yml:22` filter `Category!=Integration` (no test has that trait); `Testcontainers.MsSql`, `Microsoft.AspNetCore.Mvc.Testing` and `JsonSchema.Net` declared in `Directory.Packages.props:29-39` but referenced by no test project (`tests/*/*.csproj`) |
| Impact | Tenant isolation, EF mappings, DbUp migrations and the HTTP pipeline are not tested against a real SQL Server; the quality requirement "isolation verified against real SQL Server" is not met. The CI exclusion filter would also hide integration tests if they were added. |
| Affected quality attributes | Seguridad, Fiabilidad, Mantenibilidad |
| Recommendation | Create `tests/Radar.IntegrationTests` with Testcontainers (SQL Server, optionally Kafka/Azurite) and run it in CI; remove the `Category!=Integration` exclusion so these tests execute on the runner; remove unused package declarations otherwise. |
| Estimated effort | M |
| Acceptance criteria | An integration project runs in the PR pipeline and covers tenant filters, migrations and one full screening flow; no filter excludes it. |
| Related findings | CODE-002; coordinator lead 2 |

### CODE-004 — Spanish and English are mixed in code-level text

| Field | Value |
| --- | --- |
| Type | Confirmed defect |
| Severity | Medium |
| Confidence | High |
| Evidence | About 69 `.cs` files under `src` contain Spanish accents. Examples: validation messages `AdminRules.cs:26,37,84,98`; `ScreeningInput.cs:55,64,71,92`; webhook outcomes `WebhookDispatcher.cs:102-149`; planner messages `SearchPlanner.cs:51-72`; auth `DevelopmentAuthenticationHandler.cs:43-77`; Spanish XML docs `AdminApplicationsController.cs:43-69`, `AdminContracts.cs:52-96`; worker error messages `SearchExecutor.cs:34,82,119`; Python docstrings and messages (17 matches) `kafka_io.py:1`, `executor.py:1,39,69`, `pj.py:1,17`. English remains in identifiers and most XML docs. |
| Impact | The API contract requires "one language" (Compatibilidad AC4). Consumers receive Spanish `detail` and `errorMessage`; maintainers read two languages in one file; logs mix languages. |
| Affected quality attributes | Compatibilidad, Mantenibilidad, Usabilidad |
| Recommendation | Take an explicit policy decision: (a) API `detail` in English with stable `code`, portal localizes; or (b) keep Spanish user text but isolate it in one resource layer. Move all comments, XML docs and log messages to English. Do not change error codes. |
| Estimated effort | M |
| Acceptance criteria | Policy documented; a test fails on Spanish text in identifiers, XML docs and log messages; problem responses follow the chosen policy. |
| Related findings | CODE-005, CODE-007 |

### CODE-005 — Spanish display strings are part of the public contract (`SearchStep`)

| Field | Value |
| --- | --- |
| Type | Potential risk |
| Severity | Medium |
| Confidence | Medium |
| Evidence | `SearchStep(string Name, string State, …)` at `ScreeningContracts.cs:78`; `Name` values "Planificada", "Omitida", "Resultado reutilizado", "Encolada", "Publicada en Kafka", "Ejecución en worker {profile}" at `SearchTrace.cs:65-111`; `State` is a string too |
| Impact | Machine consumers (iHub, iHub AI) cannot branch on stable values, and changing wording becomes a breaking change. Messages also leak internal topology (Kafka, outbox relay). |
| Affected quality attributes | Compatibilidad, Usabilidad |
| Recommendation | Add a stable `Code` (enum or constant) to each step and keep `Name` as an optional human label, or move labels to the portal. Make `State` an enum. |
| Estimated effort | S |
| Acceptance criteria | OpenAPI documents the step codes; the portal renders labels from codes; a test pins the codes. |
| Related findings | CODE-004, CODE-006 |

### CODE-006 — Domain vocabulary drifts between several terms

| Field | Value |
| --- | --- |
| Type | Confirmed defect |
| Severity | Medium |
| Confidence | High |
| Evidence | Application/channel/project: `CatalogEntities.cs:21`, `AdminApplicationsController.cs:11`, `MeController.cs:38`, `ProjectView.cs:3`, `ProjectTenantView.cs:3`; tenant/client: `AdminContracts.cs:6,16,26,104`; search vs source search vs query: `SearchView` (`ScreeningContracts.cs:62`), `SourceSearch` entity, `SourceQuery`; source identifier `Source` vs `SourceCode` vs `Code` (`ScreeningContracts.cs:64`, `SearchCompletedMessage.cs:14`, `SourceDescriptor.cs:8`); `BrowserOptions.Channel` (`BrowserOptions.cs:12`) |
| Impact | Agents and developers translate the same entity differently (the risk the brief warns about); the route `me/projects` exposes a third name for an application. |
| Affected quality attributes | Mantenibilidad, Compatibilidad |
| Recommendation | Adopt the glossary in section 2, apply it to internal names and docs first, and plan contract renames only with versioning. Add the glossary to the future agent instructions. |
| Estimated effort | M |
| Acceptance criteria | Glossary committed; no new code uses banned synonyms; contract renames follow the versioning process. |
| Related findings | CODE-005, CODE-007, CODE-018 |

### CODE-007 — Spanish identifiers in code

| Field | Value |
| --- | --- |
| Type | Confirmed defect |
| Severity | Low |
| Confidence | High |
| Evidence | Method `Constancia` at `AdverseMediaScraper.cs:468`, `SecopScraper.cs:113`, `SocrataScraper.cs:121` (the grep was limited to the first matches; more may exist); class `PoderJudicialScraper` at `workers/python/radar_worker/sources/pj.py:11` |
| Impact | Violates the English-identifier rule; small but spreads by copy-paste. |
| Affected quality attributes | Mantenibilidad |
| Recommendation | Rename per section 3; keep persisted source code `PJ`. |
| Estimated effort | S |
| Acceptance criteria | Identifier check in architecture tests passes with an allow-list of zero Spanish words. |
| Related findings | CODE-004, CODE-006 |

### CODE-008 — Duplicated JSON-reading helpers and small utilities

| Field | Value |
| --- | --- |
| Type | Confirmed defect |
| Severity | Medium |
| Confidence | High |
| Evidence | Same "string property → trimmed or null" helper copied in `OsceScraper.cs:181`, `IndecopiScraper.cs:178`, `SocrataScraper.cs:160`, `SecopScraper.cs:150`, `FbiScraper.cs:150`, `IdbScraper.cs:65`, `CslFeed.cs:109`, `FrListParser.cs:60`, `FoundryRiskClassifier.cs:502`; severity normalization exists twice: `SearchResultsIngestor.cs:283` and `FoundryRiskClassifier.cs:493`; the HTML tag stripping uses an inline `Regex.Replace` in `FbiScraper.cs:164` while `HtmlTextExtractor` exists |
| Impact | Fixes to one copy do not reach the others; the catalog is designed to grow, so the copies will grow too. |
| Affected quality attributes | Mantenibilidad |
| Recommendation | Create one internal extension class in `Radar.Sources` (or `Radar.Contracts` for severity) and replace the copies; keep behaviour identical and cover it with one test. |
| Estimated effort | S |
| Acceptance criteria | One implementation per helper; copies removed; existing tests pass. |
| Related findings | CODE-009 |

### CODE-009 — Long methods and large classes with several responsibilities

| Field | Value |
| --- | --- |
| Type | Potential risk |
| Severity | Medium |
| Confidence | Medium |
| Evidence | `AdverseMediaScraper.SearchAsync` lines 56-178 (about 120) and the class is 553 lines; `FoundryRiskClassifier` 551 lines mixing prompt loading, HTTP, token cache, circuit pause and validation (`:88-585`); `ScreeningService.CreateInTransactionAsync` 55-158; `SearchResultsIngestor.CompleteInTransactionAsync` 46-129; `AdverseMediaScraper.Constancia` 468-533 builds HTML report in the scraper. Sizes were measured by line ranges, not by a complexity tool. |
| Impact | Harder review and testing, and AI changes can spread through large methods. |
| Affected quality attributes | Mantenibilidad |
| Recommendation | Measure cyclomatic complexity (analyzer or `dotnet-counters`-free tool such as Roslyn metrics), then split by responsibility: report building, classifier transport vs validation, ingestion steps. Do this after tests exist (CODE-002). |
| Estimated effort | M |
| Acceptance criteria | No method above the agreed complexity/length threshold *[Pendiente]*; behaviour unchanged. |
| Related findings | CODE-002, CODE-008 |

### CODE-010 — Static-analysis and format gates are minimal for .NET

| Field | Value |
| --- | --- |
| Type | Recommendation |
| Severity | Medium |
| Confidence | Medium |
| Evidence | `Directory.Build.props:3-8` has no `AnalysisLevel`, `AnalysisMode` or `EnforceCodeStyleInBuild`; no `.globalconfig`; `CS1591` suppressed globally (compensated by `DocumentationTests`); `.editorconfig:21-48` only covers namespaces, `this.` qualification, `var`, interface and private-field naming. The reusable CI workflow content was not inspected, so a format check may exist there. |
| Impact | Quality relies on the compiler defaults and 33 custom tests; naming of public members, constants and async suffix is not enforced. |
| Affected quality attributes | Mantenibilidad |
| Recommendation | Enable the recommended analyzers progressively and add `dotnet format --verify-no-changes` (see section 5). |
| Estimated effort | S |
| Acceptance criteria | CI fails on a new analyzer warning of the selected set and on unformatted code. |
| Related findings | CODE-011, CODE-019 |

### CODE-011 — `ConfigureAwait(false)` is used everywhere in application code

| Field | Value |
| --- | --- |
| Type | Recommendation |
| Severity | Low |
| Confidence | High |
| Evidence | About 199 occurrences in `src/Radar.Api` alone (`git grep -o`); no analyzer rule (CA2007) configures the policy |
| Impact | Noise with no effect in ASP.NET Core (no synchronization context); inconsistent if someone forgets it. |
| Affected quality attributes | Mantenibilidad |
| Recommendation | Decide the policy: remove in host/application projects, keep in libraries (`Radar.Sources`, `Radar.Execution`) if desired, and enforce with CA2007 severity per project. |
| Estimated effort | S |
| Acceptance criteria | Policy documented and enforced by analyzer config. |
| Related findings | CODE-010 |

### CODE-012 — Python code is loosely typed and hand-mirrors the C# contracts

| Field | Value |
| --- | --- |
| Type | Potential risk |
| Severity | Medium |
| Confidence | Medium |
| Evidence | `executor.py:33` returns `tuple[str, dict[str, Any]]` and `_complete(self, request, result, …)` has an untyped `result`; `kafka_io.py:34` `kind: str` and `message: dict`; `kafka_io.py:79-82` `_partition_of(msg)` without types and with a function-level import; `contracts.py:23-190` mirrors the C# messages manually and `matching.py:1` states it mirrors `NameNormalizer`/`NameSimilarity`; the only parity test is `test_name_score_matches_csharp_rules` with 3 assertions (`tests/test_worker.py`); `README.md:823` confirms no shared schema |
| Impact | Silent divergence of a score or a field changes results or breaks ingestion for the Python profile only. |
| Affected quality attributes | Compatibilidad, Fiabilidad, Mantenibilidad |
| Recommendation | Type the public surface (`OutcomeKind` enum, `ScrapeResult` for `result`), type-check in CI, and add shared JSON/score fixtures consumed by both test suites (or the planned JSON schemas). |
| Estimated effort | M |
| Acceptance criteria | `mypy --strict` passes on `radar_worker`; both suites run the same fixtures. |
| Related findings | CODE-001 |

### CODE-013 — Python consumer can redeliver a deterministic failure forever

| Field | Value |
| --- | --- |
| Type | Hypothesis |
| Severity | Medium |
| Confidence | Low |
| Evidence | `kafka_io.py:66-74`: any exception from `executor.execute` or `publisher.publish` is logged, waits 5 s and seeks back to the same offset, with no attempt counter and no dead-letter topic; only `MalformedMessage` is committed and dropped (`:60-64`) |
| Impact | If a message fails in a deterministic way after parsing (for example a bug in `completed_message`), that partition is blocked and the search expires after 15 minutes. A transient publish failure is the intended case for the retry. |
| Affected quality attributes | Fiabilidad |
| Recommendation | Confirm with a test that simulates a persistent failure; add a bounded retry and a failed-message path (publish `failed` with `WORKER_ERROR` after N attempts). |
| Estimated effort | S |
| Acceptance criteria | A test with a permanently failing executor shows the offset advances after the bounded attempts and a `failed` message is published. |
| Related findings | CODE-001, CODE-002 |

### CODE-014 — Public API contracts depend on persistence-layer types

| Field | Value |
| --- | --- |
| Type | Recommendation |
| Severity | Low |
| Confidence | High |
| Evidence | `ScreeningContracts.cs:2` `using Radar.Api.Infrastructure.Persistence;` for `ScreeningStatus`, `SearchStatus`, `SubjectType`; the enums are declared in `Infrastructure/Persistence/Statuses.cs:1-70`; `RiskLevel` is declared inside `ScreeningContracts.cs:98-104` |
| Impact | A persistence refactor can change the REST contract; the layering reads backwards. |
| Affected quality attributes | Compatibilidad, Mantenibilidad |
| Recommendation | Move the enums to a domain/screening namespace (no JSON change) and keep EF conversions by name; confirm the conversion before moving. |
| Estimated effort | S |
| Acceptance criteria | `Radar.Api.Screening` contracts compile without referencing `Infrastructure.Persistence`; OpenAPI diff is empty. |
| Related findings | CODE-006 |

### CODE-015 — An Office lock file is committed

| Field | Value |
| --- | --- |
| Type | Confirmed defect |
| Severity | Low |
| Confidence | High |
| Evidence | `git ls-files docs` lists `docs/~$Radar-presentacion-corta.pptx` |
| Impact | Repository noise; the file may hold the editor user name (not inspected). |
| Affected quality attributes | Mantenibilidad |
| Recommendation | Remove it from the index and add `~$*` to `.gitignore`. |
| Estimated effort | S |
| Acceptance criteria | The file is gone and a new lock file is ignored. |
| Related findings | Coordinator lead 5 |

### CODE-016 — The one-type-per-file rule has a 28-file known-debt allow-list

| Field | Value |
| --- | --- |
| Type | Recommendation |
| Severity | Low |
| Confidence | High |
| Evidence | `tests/Radar.ArchitectureTests/Architecture/FileLayoutKnown.txt` (28 entries, including `ScreeningContracts.cs`, `ScreeningService.cs`, `AdminContracts.cs`) |
| Impact | The debt is declared and enforced not to grow; large grouped files keep review cost high. |
| Affected quality attributes | Mantenibilidad |
| Recommendation | Burn the list down when a file is touched; do not add new entries. |
| Estimated effort | M |
| Acceptance criteria | The list only shrinks; the test still passes. |
| Related findings | CODE-009 |

### CODE-017 — The Python `PJ` scraper is a stub for an inactive source

| Field | Value |
| --- | --- |
| Type | Recommendation |
| Severity | Low |
| Confidence | High |
| Evidence | `workers/python/radar_worker/sources/pj.py:11-16` always raises `SourceError`; the source is deactivated by `V20261203000000__deactivate_pj.sql:2`; `README.md` marks it pending decision |
| Impact | Dead path that must stay in sync with contracts and tests; acceptable while the decision is pending. |
| Affected quality attributes | Mantenibilidad |
| Recommendation | Keep with a comment and a test that documents the error codes, or remove until the legal decision is made. |
| Estimated effort | S |
| Acceptance criteria | A decision is recorded in an ADR or the code is removed. |
| Related findings | CODE-001 |

### CODE-018 — No written coding standards or agent instructions for a team working with AI

| Field | Value |
| --- | --- |
| Type | Recommendation |
| Severity | Medium |
| Confidence | High |
| Evidence | No `AGENTS.md`, `.github/copilot-instructions.md` or `CLAUDE.md` (`00-inventory.md` §10); conventions exist only as `.editorconfig` and architecture tests; README has no naming or language section (`git grep` for naming terms finds only unrelated lines) |
| Impact | The quality requirement "agent-first without losing control" is not met; the glossary and language rules would live only in people's heads. |
| Affected quality attributes | Mantenibilidad |
| Recommendation | Create the instructions file from sections 2, 4 and 5 of this report, including the verification commands. |
| Estimated effort | S |
| Acceptance criteria | The file exists, is versioned and references the glossary and the gates. |
| Related findings | CODE-004, CODE-006 |

### CODE-019 — Web has no ESLint and very large single-file components

| Field | Value |
| --- | --- |
| Type | Potential risk |
| Severity | Medium |
| Confidence | Medium |
| Evidence | `web/package.json` has no lint script and no ESLint config in `git ls-files`; `web/src/app/pages/tenants/tenants-page.ts` 1205 lines, `sources-page.ts` 752, `integration-page.ts` 701 with inline `template:` and `styles:` (`tenants-page.ts`); 6 specs cover about 6 of 12 page/service classes |
| Impact | Large inline templates are hard to review and test; accessibility and style regressions are not caught automatically. |
| Affected quality attributes | Mantenibilidad, Usabilidad |
| Recommendation | Add `@angular-eslint` (including template accessibility rules), split the three components into smaller components and external templates, and add specs for the untested pages. |
| Estimated effort | M |
| Acceptance criteria | `ng lint` runs in CI; no component file exceeds the agreed size *[Pendiente]*. |
| Related findings | CODE-010 |

## 8. Summary of findings

| Severity | Count | IDs |
| --- | --- | --- |
| Critical | 0 | — |
| High | 2 | CODE-002, CODE-003 |
| Medium | 11 | CODE-001, 004, 005, 006, 008, 009, 010, 012, 013, 018, 019 |
| Low | 6 | CODE-007, 011, 014, 015, 016, 017 |
| **Total** | **19** | |

## 9. Areas not inspected and limitations

- **Not executed:** build, tests, coverage, linters, analyzers and complexity metrics. Method lengths and file sizes come from line ranges; no coverage percentage is claimed.
- **Not inspected in depth:** scraper internals beyond the files named (`SunatScraper`, `SeaceScraper`, `OffshoreLeaksScraper`, `PlaywrightBrowserProvider`, most Sanctions parsers), `RadarDbContext` and EF mappings, SQL migration contents, Angular templates and styles, `interpol.py` logic, `workers/python/radar_worker/contracts.py` field by field, and the unit-test code quality (mock usage, assertion strength).
- **Spanish text count** (`69` files) uses an accent-based `git grep`, so Spanish text without accents is under-counted. The `Constancia` method grep was limited to the first matches.
- **External:** the chassis packages (`FvIntegrityAi.Chassis.*`), the reusable workflows in `ey-org/fv-repository-workflow` (a format or lint step may exist there) and the VM runtime were not available.
- **Style judgements** against Microsoft/PEP 8 rely on those public guidelines; thresholds for length, complexity and coverage are *[Pendiente]* and were not invented.
- Security, performance, UX and architecture findings are left to their specialists; items that touch them are cross-referenced only.
