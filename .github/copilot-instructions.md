# Copilot instructions — Integrity Radar

Radar screens people and companies against public sources (sanctions, registries, adverse media) for
EY Integrity clients. Consumers call a REST API; searches run asynchronously via Kafka; results and
evidence are stored in SQL Server and Azure Blob; a webhook announces completion. An Angular portal
serves operators and EY administrators.

## Repository map

| Path | What |
| --- | --- |
| `src/Radar.Contracts` | Public DTOs and messages. Depends on nothing. |
| `src/Radar.Api` | ASP.NET Core host: REST API, DB access, migrations (`Resources/Db/Migration`), outbox, webhooks, auth. |
| `src/Radar.Worker` | Host that consumes Kafka search requests and runs sources. |
| `src/Radar.Execution` | Search execution shared by worker hosts. |
| `src/Radar.Sources` | One `ISourceScraper` per source, Playwright browser, name matching, risk classifiers. |
| `workers/python` | Python worker for `Python`-profile sources (e.g. INTERPOL). |
| `web/` | Angular portal (standalone components, signals). |
| `tests/Radar.UnitTests`, `tests/Radar.ArchitectureTests` | xUnit tests; architecture rules are enforced as tests. |
| `docs/audit/` | Technical audit (findings with evidence and acceptance criteria) and the remediation backlog. |

README.md (Spanish) is the operational manual: setup, endpoints, adding a source, QA deployment.

## Build, test, run

```powershell
dotnet build Radar.slnx            # warnings are errors (Directory.Build.props)
dotnet test Radar.slnx             # unit + architecture tests
./scripts/radar.ps1                # full local stack (SQL, Azurite, Kafka, API, worker, web, python); Status | Stop
cd web; pnpm install; pnpm test -- --watch=false; pnpm build
cd workers/python; pip install -e .[dev]; pytest
```

The internal `FvIntegrityAi.Chassis.*` packages come from the `ey-org` GitHub Packages feed; see README
"Requisitos" if restore fails. Use the `verify-radar` skill to choose and run the right checks.

## Non-negotiables

- **Architecture tests must stay green.** They enforce: XML `<summary>` on every type; one type per file
  (`FileLayoutKnown.txt` only shrinks); versioned `[ApiController]` routes; every action has
  `[Authorize]` with a `RadarPolicies` policy; no `[AllowAnonymous]`; non-admin controllers are
  `[TenantScoped]`; project dependency direction; who may touch DB/Kafka/Blob/browser; migration rules.
  Fix the code, never weaken a rule.
- **No secrets in the repo.** No credentials, connection strings, tenant/client/object IDs or internal
  host values in code, config, tests, docs or PR text. Use environment variables and GitHub
  environment secrets.
- **Integration tests are never excluded from CI.** Use Testcontainers (`Testcontainers.MsSql` is
  already referenced) so they run on the CI runner. Do not add `Category!=Integration`-style filters.
- **Tests first for fixes.** Every bug fix or audit finding gets a test that fails before the change.
- **Small PRs, conventional commit titles** (`feat:`, `fix(scope):`, `ci:` … enforced by `pr-title.yml`), on
  short-lived branches (see "Branching and merging").
- **Database changes** only via new embedded migrations `V{yyyyMMddHHmmss}__lower_snake_case.sql` in
  schema `radar`. Never edit an applied migration.
- **Contracts are public.** Changing `src/Radar.Contracts`, routes, webhook payloads or Kafka messages
  needs backward compatibility (or an explicit versioning decision) and updates to the TS/Python mirrors.

## Conventions

- C#: file-scoped namespaces, `var`, braces always, `_camelCase` fields, `I`-prefixed interfaces,
  `sealed` by default, async all the way with `CancellationToken`, `TimeProvider` for time.
- Tests: xUnit `[Fact]`/`[Theory]` with `Assert`; method names in `snake_case` describing behaviour
  (`the_deployment_classifies_the_case_as_expected`).
- Language: README, docs and portal UI are Spanish; identifiers, XML docs, comments, log messages and API contract
  text (problem details, OpenAPI descriptions) are English, with a stable `code` for localisation. Spanish literals
  that must match third-party web content go in `SpanishLiteralsAllowed.txt` with a reason. Vocabulary: `docs/glossary.md`.
  Enforced by `LanguageTests`. Do not rename v1 routes or fields (D-7).
- Files: UTF-8, LF; `*.ps1` must be UTF-8 with BOM.
- Update README.md and CHANGELOG.md (`[Unreleased]`, Spanish) when behaviour, endpoints or config change.

## Branching and merging (trunk-based)

- `main` is the trunk and must stay releasable: every merge runs `cd` and deploys to QA.
- Work on a short-lived branch from fresh `origin/main`, named `<type>/wp-NN-<slug>` (`fix/wp-13-ssrf-webhooks`);
  `<type>` is the conventional-commit type. Rebase on `origin/main` at least daily; merge within 1–2 days.
- Squash merge only (PR title = commit on `main`); the branch is deleted on merge. No `develop`, `release` or
  long-lived feature branches; never push to `main` directly.
- Large work packages ship as a sequence of small PRs (tests and refactors first, behaviour last), each leaving `main`
  working. Intermediate PRs use `Refs #N`; the last one `Closes #N`.
- Unfinished behaviour ships dark: behind a configuration option that defaults to off, following the existing options
  pattern (e.g. `Jwt:Enabled`, `FoundryClassifierOptions.IsEnabled`). Remove the switch once the feature is live.
- Database and contract changes are expand/contract: additive first, consumers migrate, removal in a later PR.
- `hotfix/**` is only for an urgent fix when `main` cannot be released; the same fix lands on `main` too.
- A red `main` is fixed first; prefer reverting the offending squash commit over piling fixes on top.

## Working from the audit

Remediation is driven by `docs/audit/backlog.md`. For a work package (`WP-NN`) or finding ID, use the
`fix-audit-finding` skill. The finding's **acceptance criteria are the definition of done**. Audit
evidence points at commit `20705f1`; re-check the current code before changing it. If a work package
depends on an open decision (`D-N`), stop and ask instead of choosing.
