# SEC report: Application Security & DevSecOps audit of Integrity Radar

Auditor: Application Security & DevSecOps Auditor. Repository `ey-org/fv-integrity-ai-radar-service`, branch `main` (HEAD `20705f1`). Read-only static review. Secrets are masked in this report.

Reference standards (official sources):
- OWASP Top 10:2021 https://owasp.org/Top10/
- OWASP API Security Top 10:2023 https://owasp.org/API-Security/editions/2023/en/0x11-t10/
- OWASP ASVS 4.0.3 https://owasp.org/www-project-application-security-verification-standard/
- OWASP Cheat Sheet Series https://cheatsheetseries.owasp.org/
- CWE https://cwe.mitre.org/

---

## 1. Executive summary and security posture

**Overall posture: solid code-level design, weak environment and process controls.** The application code has several well-built controls (tenant global query filters, per-application HMAC webhooks, a reusable SSRF-safe fetcher, strict evidence-path barriers, non-root containers, SHA-pinned reusable workflows, Trivy release gate, Dependabot). The main risks are in how it is *run* and *verified*:

1. **QA runs with `ASPNETCORE_ENVIRONMENT=Development`**, which disables JWT and enables a handler where any caller chooses application and roles (SEC-001). This is the single most severe finding. The portal nginx exposes `/api/` publicly under `https://afv.ey.com/radar/`.
2. **SSRF protection is inconsistent.** A good implementation exists (`SafeWebFetcher` + `PublicAddressPolicy`) but the webhook dispatcher and the source HTTP client do not use it (SEC-002, SEC-003).
3. **Tenant isolation has no automated proof against a real SQL Server** and does not isolate by application (SEC-005, SEC-006).
4. **No audit trail** of who queried which subject (SEC-007). Retention/deletion is pending definition.
5. **Supply-chain gates have holes**: hotfix bypass of Trivy, Python worker unscanned and unlocked, no SAST, no evidenced secret scanning or SBOM (SEC-009, SEC-010, SEC-011).

**Ability to stay secure over time.** Moderate. Dependabot with cooldowns, central package management, a lock file for web and a release scan give a good base. However: Python has no lock or update automation; images are pinned by tag only; the chassis package (JWT, headers, TLS) is an uninspected single point of trust; and there is no SAST or secret gate, so a new vulnerability class would only be caught by the weekly corporate scan. Passing the next weekly scan is feasible by closing SEC-009/010 and updating bases; staying secure needs SEC-001, 002, 006, 007 and 011.

**Findings by severity:** Critical 1, High 1, Medium 10, Low 6 (18 total). Hypotheses are marked and are not counted as confirmed.

---

## 2. Scope, method and limitations

Method: manual static review of API, Sources, Worker, Python worker, web portal, Dockerfiles, nginx, compose, workflows, Dependabot, migrations seeds, README and the coordinator inventory (`00-inventory.md`).

**Not inspected / limitations**
- No runtime verification; QA/PROD not accessible. SEC-001 is confirmed from repo documentation and code, not from a live probe.
- Chassis package `FvIntegrityAi.Chassis.*` 0.1.1 (JWT validation, issuer/audience, security headers, rate limiting, health endpoint exposure, TLS) is external and not inspected.
- Reusable workflows (`fv-repository-workflow`) and infrastructure (`fv-platform-iac`: VM, network, nginx edge, Key Vault, Blob permissions) not inspected.
- GitHub organization settings unknown: branch protection, secret scanning, push protection, code scanning.
- No scanners executed (read-only, no installs): **no CVE list is given** for dependencies or images; none is claimed.
- No penetration test. Kafka ACL/TLS in QA unknown.
- Scrapers sampled only (SUNAT, INDECOPI, Interpol, Foundry classifier); not every source.
- ADR on tenant/application model not read; intent of SEC-005 to be confirmed.
- Retention, deletion, audit-trail content and the weekly-finding closure SLA are **[Pendiente]** in the project definition; no thresholds are invented here.
- Existing weekly corporate scan reports were not provided.

---

## 3. Lightweight threat model

### Trust boundaries
| # | Boundary | Crossing data | Control observed |
|---|----------|---------------|------------------|
| TB1 | EY network / Internet → nginx portal (`afv.ey.com/radar/`) | HTTP, user tokens | nginx proxy `/api/`; no security headers, no rate limit (SEC-013) |
| TB2 | Browser / consumer apps → API | Entra JWT, headers | JwtBearer + role policies; Development handler bypass in QA (SEC-001) |
| TB3 | API → SQL Server | EF Core queries | Parameterized; tenant filters (SEC-005/006) |
| TB4 | API ↔ Kafka ↔ workers | Search requests/results | Schema version check; no auth/TLS evidenced (SEC-015) |
| TB5 | Workers → third-party sources | Scraping, credentials | Plain HTTP client (SEC-003); Chromium (SEC-012) |
| TB6 | Workers/API → Azure Blob (evidences) | Evidence files | Tenant folder barrier, managed identity |
| TB7 | API → consumer webhook | Signed JSON | HMAC-SHA256; SSRF gap (SEC-002) |
| TB8 | Worker → Azure AI Foundry | Subject name/taxId, article text | Entra auth, HTTPS (SEC-018) |
| TB9 | CI/CD → registry → VM | Images, secrets | OIDC, SHA-pinned workflows; gaps (SEC-009/010/011) |

### STRIDE summary
| Threat | Main scenario | Related |
|--------|---------------|---------|
| Spoofing | Anyone reaching QA API impersonates any application/role; email-based portal user linking | SEC-001, SEC-008 |
| Tampering | Spoofed Kafka result message; admin-edited source settings | SEC-015, SEC-003 |
| Repudiation | No record of who queried which subject | SEC-007 |
| Information disclosure | Cross-application reads in a shared tenant; source credentials returned by admin GET; SSRF response oracle | SEC-005, SEC-003, SEC-002 |
| Denial of service | No rate limit; unbounded source response reads | SEC-013, SEC-003 |
| Elevation of privilege | Development handler grants `Tenants.Manage`, `Sources.Manage`; SSRF to internal hosts | SEC-001, SEC-002 |

---

## 4. Findings table

| ID | Title | Type | Severity | Confidence |
|----|-------|------|----------|------------|
| SEC-001 | QA runs Development authentication (full impersonation) | Confirmed defect | Critical | High (docs+code); runtime unverified |
| SEC-002 | Webhook URL validation allows SSRF to private/internal addresses | Confirmed defect | High | High |
| SEC-003 | Source `settings` are admin-controlled, unrestricted outbound, returned in clear | Confirmed defect | Medium | High |
| SEC-004 | Third-party credentials committed in a migration | Confirmed defect | Medium | High |
| SEC-005 | Isolation is by tenant only, not by application | Potential risk | Medium | Medium |
| SEC-006 | No integration test proves tenant isolation on real SQL Server | Confirmed defect | Medium | High |
| SEC-007 | No audit trail of subject queries; retention/deletion undefined | Potential risk | Medium | Medium |
| SEC-008 | Portal user linking by unverified email claim | Hypothesis | Medium | Low |
| SEC-009 | Hotfix branches disable the Trivy gate | Confirmed defect | Medium | High |
| SEC-010 | Python worker outside dependency, image and scan governance | Confirmed defect | Medium | High |
| SEC-011 | No SAST, secret scanning, SBOM or provenance evidenced | Recommendation | Medium | Medium |
| SEC-015 | Kafka without evidenced authentication/TLS; message trust | Hypothesis | Medium | Low |
| SEC-012 | Chromium may run without sandbox on third-party sites | Potential risk | Low | Low |
| SEC-013 | Portal nginx lacks security headers and rate limiting; `AllowedHosts=*` | Confirmed defect | Low | High |
| SEC-014 | Demo tenants and `radar-dev-local` seeded in every environment | Confirmed defect | Low | High |
| SEC-016 | Python worker silently falls back to the Azurite dev connection string | Confirmed defect | Low | High |
| SEC-017 | Base images pinned by tag, not digest; floating SDK/tags | Recommendation | Low | High |
| SEC-018 | Subject data sent to Azure AI Foundry: authorization/residency to confirm | Hypothesis | Low | Low |

---

## 5. Findings

### SEC-001: QA runs Development authentication (full impersonation)
- **Type:** Confirmed defect (by repository documentation and code; runtime not verified)
- **Severity:** Critical
- **Confidence:** High
- **Evidence:** `README.md:811-813` (QA runs `ASPNETCORE_ENVIRONMENT=Development`; "anyone who reaches the API enters as `radar-dev-local` with all roles"); `src/Radar.Api/RadarApiConfiguration.cs:88-107` (JWT vs Development scheme gated on `Jwt:Enabled`/`IsDevelopment`); `src/Radar.Api/Infrastructure/Security/DevelopmentAuthenticationHandler.cs` (caller picks application via `X-Radar-Application` and roles via `X-Radar-Roles`, all roles by default, also `X-Api-Key`); `web/nginx.conf.template:10-24` (`/api/` proxied). Swagger also enabled in Development. README example `APP_ENV_API` shows `Jwt__Enabled=true`, contradicting the QA paragraph.
- **Impact:** Any caller reaching the API can read all tenants' screenings and evidences, create screenings, and use `Tenants.Manage`/`Sources.Manage` (create webhooks, change source settings: chains into SEC-002/003). CWE-306, CWE-285; OWASP A01:2021, A07:2021; API2:2023, API5:2023; ASVS V2, V4.
- **Affected quality attributes:** Security (Entra auth on all endpoints; no Development auth in deployed environments).
- **Recommendation:** Run QA with a non-Development environment and `Jwt:Enabled=true`. Add a startup assertion that refuses to start with the Development scheme unless an explicit local-only flag (separate from `ASPNETCORE_ENVIRONMENT`) is set and the host is loopback. Disable Swagger or protect it in QA. Until fixed, restrict network access to QA (VPN/IP allow-list at nginx). Treat QA data as potentially disclosed if it holds real subjects.
- **Estimated effort:** S (config + guard) to M (QA identity/config changes).
- **Acceptance criteria:** Unauthenticated and spoofed-header requests to every QA endpoint return 401; automated test proves the Development handler cannot register outside local; deployment config contains no `Development` environment for any deployed target.
- **Related findings:** SEC-002, SEC-003, SEC-014.

### SEC-002: Webhook URL validation allows SSRF to private/internal addresses
- **Type:** Confirmed defect (documented as known limit, README ~line 700)
- **Severity:** High (inside a corporate network)
- **Confidence:** High
- **Evidence:** `src/Radar.Api/Notifications/WebhookUrls.cs:12-21` (only https, or http on loopback, no userinfo); `src/Radar.Api/RadarApiConfiguration.cs:186-192` (dispatcher `SocketsHttpHandler` with no `ConnectCallback`); `src/Radar.Api/Admin/AdminRules.cs:69-83`; `src/Radar.Api/Notifications/WebhookDispatcher.cs` (`LastError` stores `HttpRequestException.Message`). Reusable control: `src/Radar.Sources/Web/SafeWebFetcher.cs` and `PublicAddressPolicy.cs:13-64` (covers IPv4-mapped, NAT64, 6to4, Teredo, CGNAT).
- **Impact:** A `Tenants.Manage` holder (or any caller in QA, see SEC-001) can make the API POST signed payloads to internal hosts, cloud metadata (169.254.169.254) or the API itself, and read error text via `LastError` (response oracle). DNS rebinding is not mitigated. CWE-918; OWASP A10:2021; API7:2023; ASVS V12.6; Cheat Sheet: SSRF Prevention.
- **Affected quality attributes:** Security (webhook SSRF validation).
- **Recommendation:** Reuse `PublicAddressPolicy` in a `ConnectCallback` for the webhook client (resolve once, validate, connect to the validated IP), disable redirects, keep https-only outside Development, and store a sanitized error code instead of the exception message. Allow-list per application if consumers are known.
- **Estimated effort:** S-M.
- **Acceptance criteria:** Tests reject URLs resolving to loopback, RFC1918, link-local, metadata, IPv6 mapped/NAT64 forms and a rebinding host; redirects are not followed; `LastError` contains no remote message text.
- **Related findings:** SEC-001, SEC-003.

### SEC-003: Source `settings` are admin-controlled, with unrestricted outbound HTTP and are returned in clear
- **Type:** Confirmed defect
- **Severity:** Medium
- **Confidence:** High
- **Evidence:** `src/Radar.Api/Admin/AdminRules.cs:~122-134` and `SourceAdministration.cs:62-64` (settings JSON accepted with no URL allow-list); scrapers read `listUrl`, `apiUrl`, `tokenUrl`, `baseUrl`, `queryUrl`; `src/Radar.Sources/ServiceCollectionExtensions.cs:37-46` (`SourceHttp.ClientName` with plain handler, follows redirects); `src/Radar.Sources/SourceHttp.cs` (unbounded body reads; `exception.Message` returned as `ErrorMessage`); `src/Radar.Api/Admin/AdminSourcesController.cs:16-22` (GET returns settings including credentials).
- **Impact:** A `Sources.Manage` holder can point workers at internal hosts, exfiltrate stored source credentials (for example INDECOPI) by changing `tokenUrl`, and read credentials back via the admin GET. Large responses can exhaust memory. CWE-918, CWE-209, CWE-522, CWE-770; API7:2023, A10:2021.
- **Affected quality attributes:** Security; Reliability.
- **Recommendation:** Validate settings URLs against per-source host allow-lists; route the source client through `SafeWebFetcher`-style address checks; cap response size; move credentials out of `settings` to Key Vault references and mask them in admin responses; return generic error messages.
- **Estimated effort:** M.
- **Acceptance criteria:** Admin write with a non-allow-listed host is rejected; admin GET never returns secret values; redirect to a private IP fails in a test; response size limit enforced.
- **Related findings:** SEC-002, SEC-004.

### SEC-004: Third-party credentials committed in a migration
- **Type:** Confirmed defect
- **Severity:** Medium
- **Confidence:** High
- **Evidence:** `src/Radar.Api/Resources/Db/Migration/V20261203000200__peru_more_sources.sql:11,14` (INDECOPI `password` and `clientSecret`, values masked here: `<masked>`); lines 17 and 20 (`user` and `password` keys, values masked here: `<masked>`). Code comments describe them as credentials of the public application. They end up in clear in `radar.sources.settings`.
- **Impact:** Secret scanners will flag them; migrations are immutable history, so rotation does not remove them from git. If any value is not truly public, it is exposed to all repository readers. CWE-798, CWE-312; A02:2021, A05:2021; ASVS V2.10.
- **Affected quality attributes:** Security (no secrets in code).
- **Recommendation:** Confirm with the owner whether the values are public. If not, rotate, store in Key Vault and reference by name; add a new migration removing them from settings. If public, document and add a justified, scoped secret-scanner allow rule.
- **Estimated effort:** S.
- **Acceptance criteria:** Secret scanner passes without blanket ignores; no credential values in `radar.sources.settings` or git tip.
- **Related findings:** SEC-003, SEC-011.

### SEC-005: Isolation is by tenant only, not by application
- **Type:** Potential risk (intent to be confirmed against the ADR)
- **Severity:** Medium
- **Confidence:** Medium
- **Evidence:** `src/Radar.Api/Infrastructure/Persistence/RadarDbContext.cs:~183-258` (global filter `TenantId == CurrentTenantId`; `Guid.Empty` when no tenant); `src/Radar.Api/Screening/ScreeningQueries.cs` and `src/Radar.Api/Results/EvidencesController.cs:34-44` (no `ApplicationId` filter). Positive: `EvidenceFolders.Contains` second barrier (`src/Radar.Contracts/EvidenceFolders.cs`), tenant resolution in `TenantRules.Choose`.
- **Impact:** Two applications linked to the same tenant can read each other's screenings and evidences by id. CWE-639; API1:2023 (BOLA); A01:2021; ASVS V4.2.
- **Affected quality attributes:** Security (tenant isolation); Maintainability (implicit rule).
- **Recommendation:** Decide and document whether applications sharing a tenant may see each other's data. If not, add an application filter in reads and tests.
- **Estimated effort:** M.
- **Acceptance criteria:** Test with two applications on one tenant proves the documented behavior; ADR states the rule.
- **Related findings:** SEC-006, SEC-007.

### SEC-006: No integration test proves tenant isolation on real SQL Server
- **Type:** Confirmed defect (test gap)
- **Severity:** Medium
- **Confidence:** High
- **Evidence:** `tests/Radar.UnitTests/Tenancy/TenantIsolationTests.cs:12-41` (metadata and unit-level checks only); no `Radar.IntegrationTests` project; `Directory.Packages.props` declares `Testcontainers.MsSql`, `Microsoft.AspNetCore.Mvc.Testing`, `JsonSchema.Net` but they are unused; CI runs `Category!=Integration`, which matches nothing (see inventory). Project convention (user preference): integration tests must run in CI with Testcontainers, never be excluded.
- **Impact:** Filter bypasses (`IgnoreQueryFilters` is used in the ingestor and maintenance, intentionally) or provider-specific behavior would not be detected. CWE-1059 (insufficient test coverage of security control); A01:2021.
- **Affected quality attributes:** Security (isolation tested incl. real SQL Server); Testability.
- **Recommendation:** Add an integration project using Testcontainers MsSql and `WebApplicationFactory`: two tenants, cross-read attempts on screenings, subjects, results, evidences; run in CI as a required check.
- **Estimated effort:** M.
- **Acceptance criteria:** Required CI job executes the suite on every PR; cross-tenant access returns 404/403 for every read endpoint.
- **Related findings:** SEC-005.

### SEC-007: No audit trail of subject queries; retention and deletion undefined
- **Type:** Potential risk (requirement is [Pendiente])
- **Severity:** Medium
- **Confidence:** Medium
- **Evidence:** No audit component found in `src/`; logs scope application and tenant only; `UserAdministration.cs:107,110` logs emails at Information. Subjects stored with name and tax id (`src/Radar.Api/Infrastructure/Persistence/ScreeningEntities.cs:6`); evidences in Blob.
- **Impact:** Cannot answer who queried which subject and when; no evidence for data-protection requests; no defined retention/deletion of personal data. CWE-778, CWE-532; A09:2021; ASVS V7.
- **Affected quality attributes:** Security (audit trail); Compliance.
- **Recommendation:** Pending definition: audit-record content, retention period and deletion process are **[Pendiente]** and need an owner decision. Technical proposal: append-only audit table (actor oid, application, tenant, action, subject id/hash, timestamp, correlation id), written for screening create/read and evidence download; avoid personal data in logs.
- **Estimated effort:** M.
- **Acceptance criteria:** Each screening read/create/evidence download yields one audit record attributable to a user or application; retention and deletion rules documented once defined.
- **Related findings:** SEC-005, SEC-018.

### SEC-008: Portal user linking by unverified email claim
- **Type:** Hypothesis
- **Severity:** Medium
- **Confidence:** Low
- **Evidence:** `src/Radar.Api/Infrastructure/Security/PortalUserClaimsTransformation.cs:16` (email claims `email`, `preferred_username`, `upn`), `:30` (first non-empty claim used), `:37-40` (link by email when `EntraObjectId` is null; bootstrap admin created by email), `:64-66` (`Radar:Auth:BootstrapAdmins` match), `:50-51` (`LastLoginAt` and `SaveChangesAsync` on every transformed request).
- **Impact:** If the app registration accepts multi-tenant or unverified-email identities, a user with a matching mutable claim could inherit a pre-provisioned account or admin role (nOAuth pattern). Depends on issuer/tenant validation in the chassis (not inspected). CWE-287, CWE-290; A07:2021; ASVS V3.
- **Affected quality attributes:** Security (authentication).
- **Recommendation:** Verify single-tenant authority and issuer validation. Link on `tid`+`oid` only, with an admin-confirmed first link; limit `LastLoginAt` writes.
- **Estimated effort:** S-M.
- **Acceptance criteria:** Test shows a token with a matching email but foreign `tid` is rejected; bootstrap admins documented and removable.
- **Related findings:** SEC-001.

### SEC-009: Hotfix branches disable the Trivy gate
- **Type:** Confirmed defect
- **Severity:** Medium
- **Confidence:** High
- **Evidence:** `.github/workflows/cd.yml:8` (trigger includes `hotfix/**`), `:27` (`fail-on-vulnerable: ${{ !startsWith(github.ref, 'refs/heads/hotfix/') }}`), `:60` (`scan-blocking` with the same expression): on `hotfix/**` both are off. `:80` also sets `allow-downgrade` on hotfix.
- **Impact:** Images with fixable HIGH/CRITICAL vulnerabilities can be released through the fastest path, which is also the least reviewed. CWE-1104; A06:2021.
- **Affected quality attributes:** Security (no HIGH/CRITICAL fixable vulnerabilities).
- **Recommendation:** Keep the gate on hotfixes; use a time-boxed, owner-approved waiver file for justified exceptions.
- **Estimated effort:** S.
- **Acceptance criteria:** A hotfix build with a fixable HIGH vulnerability fails.
- **Related findings:** SEC-010, SEC-011.

### SEC-010: Python worker outside dependency, image and scan governance
- **Type:** Confirmed defect
- **Severity:** Medium
- **Confidence:** High
- **Evidence:** `workers/python/pyproject.toml:10-14` (lower bounds only: confluent-kafka>=2.5, azure-storage-blob>=12.22, curl_cffi>=0.7; no lock); `.github/dependabot.yml` (no pip ecosystem, no `/workers/python` docker directory); `.github/workflows/cd.yml:40-49` (Python image not built, released or scanned); `workers/python/Dockerfile` (no OS upgrade).
- **Impact:** Unreproducible builds and unpatched dependencies and OS packages; the weekly corporate scan will be the first detection. CWE-1104, CWE-1357; A06:2021, A08:2021.
- **Affected quality attributes:** Security; Reproducibility.
- **Recommendation:** Add a lock file with hashes, Dependabot pip and docker entries, build and Trivy-scan the image in CD, add OS upgrade consistent with the other images.
- **Estimated effort:** M.
- **Acceptance criteria:** Image built and scanned per release; Dependabot opens PRs for Python and its base image; installs use pinned hashes.
- **Related findings:** SEC-009, SEC-017.

### SEC-011: No SAST, secret scanning, SBOM or provenance evidenced
- **Type:** Recommendation
- **Severity:** Medium
- **Confidence:** Medium
- **Evidence:** Absence evidence: case-insensitive search for `codeql|gitleaks|sbom|attest` in `.github/workflows/*.yml` (ci, cd, deploy, security) returned no match. `.dockerignore:14-15` lists `lefthook.yml` and `.gitleaksignore`, but neither file exists in the repository (glob `.gitleaks*` and `lefthook.yml` found nothing), so no local or CI secret-scan configuration is evidenced. Reusable workflows are not inspected, so some of these may exist there.
- **Impact:** Code-level vulnerabilities and committed secrets (see SEC-004) are found late or not at all. A05/A06/A08:2021.
- **Affected quality attributes:** Security (supply chain).
- **Recommendation:** See section 8 (gates). Verify what the reusable workflows and org settings already provide before adding.
- **Estimated effort:** M.
- **Acceptance criteria:** SAST, secret and SCA checks are required on PRs; SBOM attached to releases.
- **Related findings:** SEC-004, SEC-009, SEC-010.

### SEC-015: Kafka without evidenced authentication/TLS; message trust
- **Type:** Hypothesis
- **Severity:** Medium
- **Confidence:** Low
- **Evidence:** QA config uses `Kafka__BootstrapServers=kafka-qa:9092`; `compose.yaml` PLAINTEXT; no SASL/SSL settings in `src/` or `workers/python/radar_worker/kafka_io.py:32,57`. Mitigations: `SearchResultsConsumer.cs` checks schema version; `SearchResultsIngestor.cs` validates search id / result id match and the evidence tenant folder (`:256-257`) and takes the tenant from the stored search.
- **Impact:** A host on the network able to publish to `radar.search.completed` could inject fake results for a known search id (integrity of screening results), or read subject data from request topics. CWE-306, CWE-319; A04:2021, A07:2021.
- **Affected quality attributes:** Security; Data integrity.
- **Recommendation:** Confirm broker authentication, ACLs and TLS in `fv-platform-iac`; add SASL/TLS configuration support; consider signing result messages.
- **Estimated effort:** M.
- **Acceptance criteria:** Producers and consumers authenticate with per-service identities and ACLs; unauthenticated publish is refused.
- **Related findings:** SEC-001.

### SEC-012: Chromium may run without sandbox on third-party sites
- **Type:** Potential risk
- **Severity:** Low
- **Confidence:** Low
- **Evidence:** `src/Radar.Sources/Browser/PlaywrightBrowserProvider.cs:81-87` (launch args only `--disable-blink-features=AutomationControlled`; `ChromiumSandbox` not set, so Playwright defaults to `--no-sandbox`); one shared browser visiting SUNAT; worker image installs browser with `--with-deps` as root, runs non-root.
- **Impact:** A browser exploit from a hostile page has less containment. CWE-693; A05:2021.
- **Affected quality attributes:** Security.
- **Recommendation:** Verify effective flags; if feasible enable the sandbox with a suitable seccomp profile, otherwise document the accepted risk and keep the container unprivileged with a read-only filesystem.
- **Estimated effort:** S-M.
- **Acceptance criteria:** Documented decision; container hardening (no extra capabilities) verified in deployment config.
- **Related findings:** SEC-003.

### SEC-013: Portal nginx lacks security headers and rate limiting; `AllowedHosts=*`
- **Type:** Confirmed defect
- **Severity:** Low
- **Confidence:** High
- **Evidence:** `web/nginx.conf.template:10-14` (`/api/` proxy; `:13` appends client XFF); the only `add_header` is `Cache-Control` at `:20` (search `add_header|limit_req` over the file: no CSP, HSTS, X-Frame-Options, Referrer-Policy or X-Content-Type-Options, and no rate limiting); `src/Radar.Api/appsettings.json:12` (`"AllowedHosts": "*"`; no other `appsettings*.json` sets it). Headers may be added by the edge nginx (not inspected).
- **Impact:** Weaker defence in depth against XSS/clickjacking; no throttling of API abuse or enumeration; host header trust. CWE-693, CWE-770, CWE-1021; A05:2021; API4:2023; ASVS V14.4.
- **Affected quality attributes:** Security.
- **Recommendation:** Add headers (CSP compatible with MSAL, HSTS if served over TLS here), rate limits on `/api/`, and a concrete `AllowedHosts`.
- **Estimated effort:** S.
- **Acceptance criteria:** Header scan of the portal shows the agreed headers; limit exceeded returns 429.
- **Related findings:** SEC-001.

### SEC-014: Demo tenants and `radar-dev-local` seeded in every environment
- **Type:** Confirmed defect
- **Severity:** Low
- **Confidence:** High
- **Evidence:** `src/Radar.Api/Resources/Db/Migration/V20261201000100__seed_catalog.sql:414-438` (application `radar-dev-local` linked to demo tenants; `ihub-ai`/`integrity-plus` without `entra_app_id`); migrations run at startup (`src/Radar.Api/Program.cs:22`).
- **Impact:** Combined with SEC-001 the dev application and demo tenants are directly usable; in production, dormant privileged identity records remain. CWE-1188; A05:2021.
- **Affected quality attributes:** Security.
- **Recommendation:** Seed dev/demo data only in Development; deactivate or remove in deployed environments.
- **Estimated effort:** S.
- **Acceptance criteria:** No `radar-dev-local` row in QA/PROD databases.
- **Related findings:** SEC-001.

### SEC-016: Python worker silently falls back to the Azurite development connection string
- **Type:** Confirmed defect
- **Severity:** Low
- **Confidence:** High
- **Evidence:** `workers/python/radar_worker/settings.py:8-12,38-40` (well-known public Azurite key used when `RADAR_EVIDENCES_CONNECTION_STRING` is unset); Kafka default `localhost:9094`.
- **Impact:** Not a real secret, but a production misconfiguration would write evidences to a local emulator and silently lose them (integrity/availability, and a scanner finding). CWE-1188, CWE-798.
- **Affected quality attributes:** Security; Reliability.
- **Recommendation:** Fail at startup when neither storage setting is provided outside an explicit dev flag.
- **Estimated effort:** S.
- **Acceptance criteria:** Worker refuses to start without configured storage unless a dev flag is set.
- **Related findings:** SEC-010.

### SEC-017: Base images pinned by tag, not digest
- **Type:** Recommendation
- **Severity:** Low
- **Confidence:** High
- **Evidence:** Dockerfiles use `mcr.microsoft.com/dotnet/aspnet:10.0`, `python:3.12-slim`, nginx-unprivileged tag; `compose.yaml` `mssql/server:2022-latest`; `global.json` `rollForward: latestMajor`. Mitigation: OS package upgrade in API, worker and web images (repo convention for the Trivy gate).
- **Impact:** Non-reproducible builds, silent base changes. CWE-1104; A08:2021.
- **Affected quality attributes:** Security; Reproducibility.
- **Recommendation:** Pin by digest and let Dependabot docker update digests; avoid `latest` tags.
- **Estimated effort:** S.
- **Acceptance criteria:** All base images referenced by digest; Dependabot updates them.
- **Related findings:** SEC-010.

### SEC-018: Subject data sent to Azure AI Foundry: authorization/residency to confirm
- **Type:** Hypothesis
- **Severity:** Low
- **Confidence:** Low
- **Evidence:** `src/Radar.Sources/Classification/FoundryRiskClassifier.cs:180-193` (subject `name`, `country`, `taxId` placed in the request) and `:196-` (article in the same input); `:20` and `FoundryClassifierOptions.cs:5` (Entra only, `DefaultAzureCredential`); `FoundryRiskClassifier.cs:119` (endpoint must be https); `:260` (strict `json_schema`) and `:326-337,381-384` (literal-quote validation, mitigates prompt injection).
- **Impact:** Personal data processing by an external AI service needs documented authorization and residency; undefined retention. CWE-359; A04:2021.
- **Affected quality attributes:** Security; Compliance.
- **Recommendation:** Confirm approval of the Foundry account for this data class and its retention settings; minimize fields sent.
- **Estimated effort:** S.
- **Acceptance criteria:** Written approval and data-flow entry; fields sent are the minimum needed.
- **Related findings:** SEC-007.

---

## 6. Dependency and container security inventory

No scanner was run (read-only); versions come from the repository and carry **no vulnerability claim**.

| Area | Component | Version / source | Notes |
|------|-----------|------------------|-------|
| .NET | SDK / runtime | 10.0.100 / aspnet 10.0 | `rollForward: latestMajor` |
| .NET | Chassis `FvIntegrityAi.Chassis.*` | 0.1.1 (GitHub Packages, internal) | Not inspected; holds auth, headers, health |
| .NET | AngleSharp | 1.11.0 | Parses third-party HTML |
| .NET | Azure.Identity / Storage.Blobs | 1.21.0 / 12.30.1 | |
| .NET | Confluent.Kafka | 2.16.0 | |
| .NET | EF Core SqlServer | 10.0.14 | |
| .NET | Microsoft.Playwright | 1.65.1 | Bundled Chromium |
| .NET | JwtBearer, OpenTelemetry, Swashbuckle.SwaggerUI, Pkcs | 10.0.14 / 1.20.x / 10.3.1 / 10.0.14 | Transitive pins; central package management |
| .NET | nuget.config | nuget.org + mapping for chassis | Source mapping present (positive) |
| Python | confluent-kafka, azure-storage-blob, curl_cffi, optional ddddocr | `>=` bounds, no lock | SEC-010 |
| Web | Angular 22.2.x, `@azure/msal-browser` ^5.31.0 | pnpm 10.12.4 with `pnpm-lock.yaml`, Node >=22.22.3 | MSAL cache in sessionStorage |
| Images | Api, Worker, Web, Python | tag-pinned bases | Api/Worker/Web run OS upgrade, non-root; Python uid 10001 without upgrade; worker installs Chromium as root |
| Compose (dev) | mssql 2022-latest, Kafka, Azurite | SQL `sa` published on all interfaces, Kafka PLAINTEXT | Development only |
| CI | Workflows | Reusable workflows pinned by SHA (v2.1.0), `permissions` minimal, OIDC for Azure | Trivy blocking on release, dependency review per PR, Dependabot (nuget, npm, docker, actions, compose) with cooldowns |
| Repo | `.dockerignore` excludes `.env`, `.git`, `.github`, tests; `.gitignore` excludes `.env`; no key/cert files tracked; CODEOWNERS with admin ownership of `.github/` | | positive |
| Build | `-Dockerfile` nuget token passed as build secret; `--store-password-in-clear-text` only in a discarded build stage | | Low, accepted |

---

## 7. Positive controls observed
- Tenant global query filters on all tenant tables, with an architecture test that enforces it (`TenantIsolationTests`, ArchitectureTests).
- Tenant resolution restricts applications to linked tenants unless `Tenants.Manage`.
- Evidence download: tenant folder barrier, `nosniff`, `CSP: sandbox`, attachment disposition.
- Webhook signing: HMAC-SHA256 over `{timestamp}.{body}`, constant-time verification, per-application secret from configuration, retry with backoff.
- Exact-origin CORS allow-list, empty by default.
- Parameterized SQL (no `ExecuteSqlRaw`); no unsafe deserialization, no TLS validation bypass found.
- Production portal config has no dev auth; MSAL with PKCE; Angular sanitization; evidence fetched with Bearer token.
- Foundry uses Entra auth and strict output schema.
- Pipeline: SHA-pinned reusable workflows, minimal permissions, OIDC, Trivy release gate, dependency review, Dependabot.

---

## 8. Remediation priorities and secure acceptance criteria

| Priority | Findings | Rationale |
|----------|----------|-----------|
| P0 (now) | SEC-001 | Unauthenticated full access to a deployed environment |
| P1 | SEC-002, SEC-003, SEC-004, SEC-009 | Exploitable chains behind SEC-001; secret and gate hygiene |
| P2 | SEC-005, SEC-006, SEC-007, SEC-010, SEC-011, SEC-015 | Proof of isolation, audit, supply chain |
| P3 | SEC-008, SEC-012, SEC-013, SEC-014, SEC-016, SEC-017, SEC-018 | Hardening and confirmations |

Global secure acceptance criteria: Entra auth on every endpoint in every deployed environment; isolation proven in CI on SQL Server; no secrets in code, images or logs; webhook HMAC and SSRF validation enforced for webhooks and source calls; no fixable HIGH/CRITICAL findings at release; audit trail per the definition once the [Pendiente] items are decided.

### Proposed gates
| Gate | Proposal | Blocking level |
|------|----------|----------------|
| SAST | CodeQL (C#, JavaScript/TypeScript, Python) on PR and weekly schedule | Block new high-severity results on PR |
| SCA | Dependency review (exists) plus NuGet/npm/pip audit in CI; Dependabot for pip and Python docker | Block fixable HIGH/CRITICAL |
| Secrets | Secret scanning with push protection plus gitleaks in CI (a `.gitleaksignore` is already referenced) | Block on any finding not in a reviewed allow list |
| Container | Trivy on all four images including Python, on release and nightly, HIGH/CRITICAL fixed only; no hotfix bypass | Block release |
| Supply chain | SBOM and provenance attestation on release images; digest-pinned bases | Report first, then block |
| Tests | Integration suite (Testcontainers MsSql) including isolation tests as required check; no category exclusion | Block merge |

### Weekly scan remediation workflow
1. **Intake:** the weekly corporate scan report is registered as issues, one per finding, tagged by component and severity.
2. **Triage:** security lead confirms exploitability and whether a fix exists; false positives documented, never silently suppressed.
3. **Ownership:** each issue gets an owner and a target date. **The closure SLA per severity is [Pendiente]**; no deadlines are proposed here.
4. **Fix or waiver:** fix by dependency/base-image update (Dependabot PR) or a time-boxed waiver approved by the security owner and recorded in the repository.
5. **Verify:** re-run Trivy/SCA in CI; close only on a clean result.
6. **Report:** weekly summary of open/closed, ageing and waivers to the product owner.
7. **Improve:** root-cause recurring findings (for example stale bases) into automation (digest pinning, nightly rebuild).

---

## 9. Pending definition ([Pendiente])
- Closure SLA for weekly security findings.
- Audit-trail content, retention and deletion of personal data (SEC-007).
- Whether applications sharing a tenant may see each other's data (SEC-005).
- Authorization and residency for Foundry processing (SEC-018).
