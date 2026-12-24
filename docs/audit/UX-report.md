# UX/UI & Frontend Engineering audit — Integrity Radar portal (`web/`)

- **Auditor:** UX/UI & Frontend Engineering (prefix `UX`). Repo `ey-org/fv-integrity-ai-radar-service`, branch `main`, HEAD `20705f1`.
- **Method:** static, read-only review of every tracked file under `web/` (≈180 KB of source). Nothing was built, run, installed or sent to external services. Contrast ratios are computed by hand from the tokens and are estimates.
- **Verification labels:** each finding is **Confirmed defect** (provable from code), **Potential risk**, **Hypothesis** (needs the running app or user testing) or **Recommendation**. Section 9 lists what must be validated at runtime.
- **Reference standard:** WCAG 2.2 AA (`https://www.w3.org/TR/WCAG22/`). The accessibility target level is still *[Pendiente: confirmar nivel]* in the quality-attribute table; AA is used as the brief's reference.
- **Inventory corrections:** `@angular/*` and `@angular/cdk` resolve to **22.3.0** in `web/pnpm-lock.yaml:143,179` (package.json ranges are `^22.2.x`); the portal has **7** spec files (24 `it()`), not 6; routes: 8 screens (`web/src/app/app.routes.ts:6-47`), confirming inventory lead 7 (see UX-026).

---

## 1. UX and frontend architecture assessment

### 1.1 Stack (verified)

| Aspect | Finding | Evidence |
| --- | --- | --- |
| Framework | Angular 22 (lock: 22.3.0), standalone components, signals, `@angular/build:application`, strict TS 6 + `strictTemplates` | `web/package.json:15-23`, `web/tsconfig.json:3-18`, `web/angular.json:27` |
| Zone / change detection | No explicit zoneless or `provideZonelessChangeDetection`; default config | `web/src/app/app.config.ts:8-15` |
| Routing | Flat lazy routes (`loadComponent`), Spanish paths, titles per route, `withComponentInputBinding`; **no guards, no resolvers** | `web/src/app/app.routes.ts:3-50` |
| State | Root services with signals: `AuthService`, `TenantService` (project/tenant in `localStorage`); pages hold their own signals; **no store, no cache, no shared resource layer** | `core/auth/auth.service.ts:12-17`, `core/tenant/tenant.service.ts:19-33` |
| API access | One `RadarApi` wrapping `HttpClient` into `Promise`s (`firstValueFrom`); one functional interceptor adds Bearer + `X-Radar-Application`/`X-Radar-Tenant` | `core/api/radar-api.ts:23-180`, `core/http/identity.interceptor.ts:10-40` |
| Auth | MSAL (auth code + PKCE) executed in `provideAppInitializer`, tokens in `sessionStorage`; dev mode simulates identity with headers | `auth.service.ts:22-52`, `app.config.ts:11`, `environment.ts:7` |
| Forms | Template-driven `FormsModule` on 3 pages (new search, users, tenants); other inputs are manual `(input)` handlers | grep `FormsModule` → `new-screening-page.ts`, `users-page.ts`, `tenants-page.ts` |
| Styling | Plain SCSS: global tokens (`styles/_tokens.scss`) + minimal global primitives (`shared/styles/_base.scss`) + per-component inline `styles` | `styles.scss:1-2` |
| Component library | **None.** `@angular/cdk` is declared but never imported | `package.json:14`; grep `angular/cdk` in `web/src` → 0 hits |
| i18n | UI strings hard-coded in Spanish; no `@angular/localize`, no `LOCALE_ID` | grep → 0 hits |
| Tests | 24 Vitest cases in 7 specs; no a11y or e2e tooling | see UX-023 |
| Hosting | nginx-unprivileged; `/api/` proxied; `config.json` generated from env; `<base href>` rewritten with `sub_filter` | `web/nginx.conf.template:10-29` |

### 1.2 Architecture strengths (keep)

- Modern Angular idioms (standalone, signals, `input.required`, lazy routes, strict templates) and a small bundle budget (650/700 kB, `angular.json:45-56`).
- Per-route `title` (WCAG 2.4.2), `<html lang="es">` (3.1.1), `aria-label` on icon-only buttons and filters, `role="alert"`/`role="status"` on messages, `aria-sort` + real `<button>` sort headers (`sources-page.ts:76-86`), `aria-expanded` on disclosure buttons, `aria-label="Principal"` on `<nav>`.
- Clear design tokens (colour, spacing, radius, focus ring) with semantic status colours and tone maps in one place (`entities/labels.ts:5-83`) — status is always conveyed by text, not colour alone.
- Context (project + client) is injected centrally by the interceptor; pages are recreated on context change so they cannot show stale tenant data (`app-shell.ts:132, 365-366`).

### 1.3 Architecture weaknesses (summary; details in findings)

1. Presentation, data access and business logic live together in very large inline-template components: `tenants-page.ts` 1 253 lines, `sources-page.ts` 792, `integration-page.ts` 726 (UX-014, UX-015).
2. No shared UI kit: tables, pager, toolbar, icon buttons, dialogs, drawers and the multi-select picker are re-implemented per page, with duplicated CSS and logic (UX-014).
3. Accessibility primitives (focus trap, overlay, listbox, menu) are hand-rolled and incomplete although CDK is already installed (UX-002, UX-003, UX-018, UX-019).
4. Authorization is only reflected by hiding menu links; routes and page actions are not role-aware (UX-004).
5. Error handling and resilience are page-by-page and inconsistent (UX-005, UX-016, UX-017).

---

## 2. User-journey friction points

| # | Journey (role) | Friction | Finding |
| --- | --- | --- | --- |
| J1 | Operator creates a screening (`/buscar`) | Source picker is a pseudo-listbox with no keyboard model; resubmitting after a timeout creates a new idempotency key; switching client in the sidebar silently discards the typed form | UX-003, UX-006, UX-027 |
| J2 | Operator watches a running screening (`/busquedas/:id`) | Polls every 3 s forever on error; no announcement of progress; no partial results until completion | UX-005, UX-010, UX-024 |
| J3 | Operator reviews results and evidence | **Evidence cannot be downloaded from the UI**; every source is a collapsed `<details>`; no severity-first ordering or filter; several finding fields never shown | UX-001, UX-024 |
| J4 | Operator reviews history (`/busquedas`) | Plain "Cargando…" states, inconsistent date formats, hidden columns on mid-size screens | UX-009, UX-010, UX-013 |
| J5 | Admin configures a client's sources (`/clientes`) | 1 250-line screen mixing project, client and source management in a drawer without focus handling; remove-client has no confirmation | UX-002, UX-007, UX-014 |
| J6 | Admin edits/deletes a global source (`/fuentes`) | Edit dialog is not keyboard-safe; delete uses native `confirm()`; same page also edits per-client selection; Operators see the same controls | UX-002, UX-004, UX-007 |
| J7 | Admin invites/deactivates users (`/usuarios`) | Page has no component styles (relies on global defaults), no confirmation to deactivate | UX-007, UX-014 |
| J8 | Integrator reads `/integracion` | Dead `/swagger` link behind nginx, hard-coded endpoint table, clickable rows without keyboard, tabs without panels | UX-003, UX-011, UX-021 |
| J9 | Any user, first load | Full-page redirect to Entra inside the app initializer (blank page); load failure says "Intenta de nuevo" without a retry control | UX-017, UX-025 |
| J10 | Any user, switching project/client | Context lives in a small sidebar widget; no page-level context banner; the switcher is not keyboard/screen-reader complete | UX-027, UX-028 |

Items marked in findings as **Hypothesis** need observation or user tests (Section 9).

---

## 3. Component inventory and reuse opportunities

| Pattern | Where implemented (each re-implemented) | Reuse candidate |
| --- | --- | --- |
| App shell + side nav + context switcher | `widgets/app-shell/app-shell.ts` | `ShellLayout`, `NavItem`, `ContextMenu` (CDK menu/overlay) |
| Page header (`.page-head`) | global `_base.scss:44-55` | keep; formalise as `PageHeader` |
| Data table with toolbar, sort, pager, sticky actions column | `screenings-page.ts:36-101`, `executions-page.ts:~55-135`, `sources-page.ts:65-183`, `tenants-page.ts:77-143`; global `table.grid` used only on detail/integration | one `DataTable`/`Pager`/`TableToolbar` (or CDK table) |
| Icon button with SVG, `title` + `aria-label` | screenings, executions, sources, tenants (~12 inline SVGs) | `IconButton` + icon registry |
| Status badge by tone | global `.badge` + `labels.ts` | `StatusBadge` taking `Tone` |
| Alerts (`error`, `info`, `warn`) | global `.alert` (`error`, `info` only); `.alert.warn` redefined in `screening-detail-page.scss:91-97` | `Alert` with all tones |
| Multi-select source picker | `new-screening-page.ts:65-128 (+css 160-316)` and `tenants-page.ts:280-330` (identical markup/CSS) | one `SourcePicker` (CDK listbox/overlay) |
| Dropdown (project / client) | `integration-page.ts:105-160` custom `dd`; shell context menu; native `<select>` elsewhere | one `Select`/`Menu` |
| Modal dialog / drawer | `sources-page.ts:185-211` (centered dialog), `tenants-page.ts:147-149` (drawer) | one `Dialog`/`Drawer` with focus trap |
| Disclosure | native `<details>` on detail page | acceptable; wrap for consistent style |
| Tabs | `integration-page.ts:287-301` | CDK/Angular Aria tabs |
| Code block + copy | `integration-page.ts:304-320` | `CodeBlock` |
| Forms | `.field` global (`_base.scss:89-114`) vs. ad-hoc `label` + input in sources dialog and users toolbar | `FormField` with error/hint wiring (`aria-describedby`) |
| Empty / loading states | `.empty`, `.none`, plain text "Cargando…" | `EmptyState`, `Loading` (with `role="status"`) |

---

## 4. Design-system gap analysis

Reference: the product states it follows the iHub AI base (`fv-integrity-ai-web`) and that a mandatory corporate EY design system is **[Pendiente: confirmar]**. No corporate DS package, documentation or token source exists in this repo, so conformance to an EY standard cannot be assessed. The portal uses EY Yellow (`--brand: #ffe600`) with near-black ink (`_tokens.scss:2-8`); the declared font stack is `'Inter', 'Segoe UI', …` (`_tokens.scss:40`) but no font is loaded (UX-029).

| Dimension | Current state | Gap |
| --- | --- | --- |
| Colour tokens | Brand/ink/chrome, neutrals, 4 semantic pairs (`_tokens.scss:2-24`) | ≥ 14 raw hex values in components (`tenants-page.ts:629,695,752,880-881,903-907`, `screening-detail-page.scss:94-95`, `sources-page.ts:278`, `integration-page.ts:557-558`); no dark/high-contrast token set; no neutral-tone CSS |
| Typography | Base 14 px; h1 22 px, h2 16 px; h3 unset; many 11–13 px labels | No type scale tokens; sizes in `px` (do not follow user font-size preference); font not loaded |
| Spacing | `--space-1…6` | Components also use raw 6/9/10/14/20 px values |
| Radius / elevation | 3 radii + 1 shadow | Hard-coded 14/16/999 px and bespoke shadows in pages |
| Components | `.btn`, `.field`, `.alert`, `.badge`, `.card`, `table.grid` | Missing: dialog, drawer, menu, select, listbox, tabs, pager, table, toast, tooltip, skeleton, pagination; `.btn.danger`, `.btn.small`, `.icon-btn` defined locally |
| Focus | Global `:focus-visible` box-shadow ring | See UX-008 |
| Motion | None (no animations) | No reduced-motion concerns today; define motion tokens before adding any |
| Documentation | None (no Storybook/docs, no component spec) | Needed before multi-product reuse |
| Theming/branding | Single theme | Confirm EY mandatory tokens/fonts before extending |

---

## 5. Component library decision matrix

**Scope and caveats.** The brief orders options as: (1) EY internal design system, (2) Angular Aria / CDK, (3) Angular Material, (4) external libraries. No corporate EY component library was provided or found in the repo (the brief's request to inspect corporate DS cannot be fulfilled; *[Pendiente]*). Scores for external options come from general knowledge, **not** from this audit's evidence: I did not access the network or package registries, so maintenance activity, advisories, licences and Angular 22 compatibility **must be verified** (npm, GitHub advisories, `pnpm audit`, `ey-org` approved-dependency list) before a decision. Scale: ● strong, ◐ partial, ○ weak, ? unknown/unverified.

| Criterion | EY internal DS (if it exists) | Angular CDK (already installed, 22.3.0 in lock) | Angular Aria (`@angular/aria`) | Angular Material | Other maintained libs (e.g. PrimeNG, Spartan/ng-primitives, NG-ZORRO) |
| --- | --- | --- | --- | --- | --- |
| Corporate design compatibility | ● by definition — **? existence/mandate pending** | ◐ unstyled; fully tokenised by us | ◐ unstyled | ◐ needs custom theme to match EY/iHub AI; opinionated Material look | ○/◐ opinionated looks; theming effort varies |
| Security advisories / maintenance | ? internal | ● Angular team, versions locked to Angular major | ? verify maturity (newer package) and Angular 22 support | ● Angular team | ? verify per library |
| Dependency footprint | ? | ● already in lockfile, tree-shakable | ◐ new package, small | ◐ adds Material + theming CSS (largest of the Angular-team options; watch the 650/700 kB budget) | ○ typically larger; extra transitive deps |
| Accessibility | ● if the DS is audited | ● behaviours (focus trap, listbox, menu, overlay, live announcer) | ● ARIA patterns for headless components | ● generally good, WCAG-oriented | ? verify |
| Customisation | ● | ● full control; cost = we write the visuals | ● | ◐ MDC tokens/theming; deep overrides are brittle | ◐ varies |
| Licensing / corporate approval | ? | MIT, Angular team (verify against EY policy) | MIT (verify) | MIT (verify) | ? each needs approval |
| Framework compatibility | ? | ● Angular 22 | ? confirm availability for 22 | ● Angular 22 | ? |
| Long-term maintainability / migration cost | ● if adopted by iHub AI | ● lowest lock-in; code stays in repo (shadcn-like) | ◐ API stability to verify | ◐ version-coupled upgrades; style overrides accumulate | ○ highest lock-in |

**Decision proposal (for the architect to ratify):**

1. Confirm whether a mandatory EY design system / `fv-integrity-ai-web` component set exists and is consumable; if so adopt it first (brief priority 1).
2. Otherwise build the shared UI kit in-repo on **Angular CDK** (already a dependency) for dialog, overlay, menu, listbox, focus trap and live announcer, styled with the existing tokens. This gives the "owned code" benefit of shadcn/ui without a new dependency. Evaluate Angular Aria for tabs/listbox once its status for Angular 22 is verified.
3. Use Angular Material only for components that are costly to build (e.g. date picker, complex table features) and only if the EY brand can be reproduced via theming; do not adopt it wholesale for appearance.
4. Add any external library only with a verified advantage, security review and corporate approval.

---

## 6. Findings

Format per the shared Finding format. `path:line` references are relative to the repository root. WCAG references: `https://www.w3.org/TR/WCAG22/`.

### UX-001 — Evidence cannot be opened or downloaded from the portal

| Field | Value |
| --- | --- |
| Type | Confirmed defect |
| Severity | High |
| Confidence | High |
| Evidence | `web/src/app/core/api/radar-api.ts:170-174` (`evidence()` unused by any page); `web/src/app/entities/labels.ts:125-128` (`evidenceFileName()` only used by its spec); `web/src/app/entities/radar.models.ts:199-216` (`Evidence{href,kind,…}`, `SourceResult.evidences`); `web/src/app/pages/screening-detail/screening-detail-page.html:168-232` renders findings and `retrievedAt` but nothing from `evidences`. grep `evidenc` in all templates → 0 hits. |
| Impact | The product promise is "auditable evidences"; EY Forensic users can see findings but cannot retrieve the captured proof in the UI (only via API). The usability criterion "evidencias descargables" is unmet. Dead code gives a false impression of the feature. |
| Affected quality attributes | Usabilidad |
| Recommendation | Show an "Evidencia" column/links per finding/source (kind, hash, date) that download through `RadarApi.evidence()` with `evidenceFileName()` (authenticated blob download, not a plain anchor, because the endpoint needs the Bearer token). Handle 404/expired evidence with a clear message. |
| Estimated effort | S |
| Acceptance criteria | For a completed screening with evidences, each evidence is listed and downloads with the expected file name; keyboard operable; failure shows an actionable message; unit test covers download + error. |
| Related findings | UX-024 |

### UX-002 — Dialogs, drawer and menus lack focus management and keyboard handling

| Field | Value |
| --- | --- |
| Type | Confirmed defect |
| Severity | High |
| Confidence | High |
| Evidence | `sources-page.ts:185-211` (`role="dialog" aria-modal="true"` on a `<form>`, no `aria-labelledby`, no Escape handler, no initial focus, no focus trap/return; closes by overlay click only); `tenants-page.ts:147-149` (drawer: `aria-label="Edición"` generic, Escape handled but no trap/initial focus/restore); `app-shell.ts:24-66` (context menu: no Escape, no outside-click close, no focus handling); `new-screening-page.ts:86-87`, `tenants-page.ts:298-299` (backdrop `div` with click only). grep `.focus(` and `cdkTrapFocus` → 0 hits. |
| Impact | Keyboard and screen-reader users can tab behind an `aria-modal` dialog, lose their place on close, and cannot dismiss the sources dialog with Escape. Violates WCAG 2.1.2/2.4.3/2.4.11 intent and 4.1.2 for the modal pattern; admin tasks (sources, clients) are the most dialog-heavy. |
| Affected quality attributes | Usabilidad |
| Recommendation | Replace with one `Dialog`/`Drawer` built on CDK (`cdk-dialog` or `CdkTrapFocus` + `Overlay`): initial focus, trap, Escape, restore focus, `aria-labelledby`, inert background. Same for the context menu (`cdkMenu`) and pickers. |
| Estimated effort | M |
| Acceptance criteria | Keyboard-only walkthrough: open → focus moves inside; Tab cycles inside; Escape closes; focus returns to the trigger; screen reader announces the title. Automated test per component. |
| Related findings | UX-003, UX-014, UX-018, UX-019, UX-027 |

### UX-003 — Invalid or incomplete ARIA widget patterns (listbox, option, tabs)

| Field | Value |
| --- | --- |
| Type | Confirmed defect |
| Severity | Medium |
| Confidence | High |
| Evidence | `new-screening-page.ts:87,104-108`, `tenants-page.ts:299,316-324`: `role="listbox" aria-multiselectable` wraps a search `input`, buttons and `label`+checkbox rows (listbox may only own `option`s; no arrow-key model). `integration-page.ts:119-127,150-158`: `<li><button role="option">` without `aria-selected` and `li` not `role="presentation"`; triggers use `aria-haspopup="listbox"`. `integration-page.ts:287-301`: `role="tablist"`/`role="tab"` with no `tabpanel`, `aria-controls`, roving tabindex or arrow keys. `app-shell.ts:28`: `aria-haspopup="true"` (= menu) on a panel of plain buttons. |
| Impact | Assistive technologies announce widgets whose contract is not met (WCAG 4.1.2, 1.3.1), producing confusing or silent interaction. Hand-rolled semantics are worse than plain native controls. |
| Affected quality attributes | Usabilidad |
| Recommendation | Either drop the roles and use native semantics (disclosure button + checkbox group in a `fieldset`, which the pickers already contain) or use CDK listbox/menu/tabs (or Angular Aria) that implement the full keyboard model. |
| Estimated effort | M |
| Acceptance criteria | axe/Lighthouse report no `aria-required-children`/`aria-allowed-role` errors; arrow-key navigation works where a widget role remains; screen reader test of the picker and tabs. |
| Related findings | UX-002, UX-019 |

### UX-004 — Role-based UI is cosmetic: no route guards; admin actions shown to Operators

| Field | Value |
| --- | --- |
| Type | Confirmed defect |
| Severity | Medium |
| Confidence | High |
| Evidence | `app.routes.ts:3-50` (no `canActivate`/`canMatch`); `app-shell.ts:87-113` hides admin links only; `app-shell.ts:9,357-363` treats `/clientes`, `/ejecuciones`, `/integracion`, `/usuarios` as "admin" URLs only to bypass the empty-client message; `sources-page.ts:126-147` edit/disable/delete buttons and `sources-page.ts:755` (`adminSources().catch(() => [])`) are rendered for any role; no `isAdmin` check in `sources-page.ts` (grep). Per inventory the API enforces `Sources.Manage`/`Tenants.Manage` (`PortalRoles.cs:4-18`), so this is a UX/consistency defect, not an authorization bypass. |
| Impact | Operators see controls that return 403 and can open admin screens by URL, producing error banners instead of a clear "no permission" experience; admin-only global-catalogue operations share a page with per-client selection, raising the chance of accidental use. |
| Affected quality attributes | Usabilidad, Seguridad (defence in depth) |
| Recommendation | Add a functional `adminGuard` on admin routes (redirect/forbidden page), hide or disable manage actions for Operators using `AuthService.isAdmin()`, and split "global catalogue admin" from "my client's sources". |
| Estimated effort | S |
| Acceptance criteria | An Operator navigating to `/usuarios` sees the forbidden page; `/fuentes` shows no edit/delete for Operators; unit tests for the guard. |
| Related findings | UX-007 |

### UX-005 — Detail page polls forever on persistent errors, without back-off

| Field | Value |
| --- | --- |
| Type | Confirmed defect |
| Severity | Medium |
| Confidence | High |
| Evidence | `screening-detail-page.ts:193-218`: on any error `refresh()` falls through to `schedule(id)`, and `schedule()` re-arms while `screening() === null` (e.g. 404/403/401 before the first success); interval fixed at 3 s (`POLL_INTERVAL_MS`, line 36); no `document.visibilityState` pause; no attempt cap. |
| Impact | A wrong/expired id or revoked access hammers the API every 3 s from every open tab, and the user sees a permanent error banner. Also contributes to load on a shared VM. |
| Affected quality attributes | Fiabilidad, Eficiencia |
| Recommendation | Stop on 4xx; exponential back-off on 5xx/network; pause while the tab is hidden; optionally server-sent updates later. |
| Estimated effort | S |
| Acceptance criteria | Unit test with fake timers: 404 → no further requests; 500 → intervals grow; hidden tab → no polling. |
| Related findings | UX-017 |

### UX-006 — A new `Idempotency-Key` is generated per attempt, defeating retry protection

| Field | Value |
| --- | --- |
| Type | Potential risk |
| Severity | Low |
| Confidence | Medium |
| Evidence | `new-screening-page.ts:411` and `screening-detail-page.ts:153` call `crypto.randomUUID()` inside each submit; the key is not kept across retries. |
| Impact | If the response is lost (timeout, proxy `proxy_read_timeout 120s`, network), a user retry creates a second screening that fans out across up to 40 sources, double-charging cache/quotas and cluttering history. |
| Affected quality attributes | Fiabilidad, Eficiencia |
| Recommendation | Generate the key once per form intent (when the form is dirtied/initialised) and reuse it until success or form change. |
| Estimated effort | S |
| Acceptance criteria | Test: two consecutive submits after a network error send the same key; after success a new key is minted. |
| Related findings | — |

### UX-007 — Destructive and high-impact actions have inconsistent or no confirmation

| Field | Value |
| --- | --- |
| Type | Confirmed defect |
| Severity | Medium |
| Confidence | High |
| Evidence | `sources-page.ts:637` (native `confirm()` for deleting a catalogue source; not themeable/accessible-consistent); no confirmation for removing a client from a project (`tenants-page.ts:369,1172-1181`), deactivating a user (`users-page.ts:79-87`), disabling a source globally (`sources-page.ts:134`), or cancelling a running screening (`screening-detail-page.html:41`). `change()` in `users-page.ts:131-142` also reloads silently after a failed update. |
| Impact | One misclick can remove a client's configuration, lock a user out or disable a source for all tenants. The wording "no se puede deshacer" exists for only one action. |
| Affected quality attributes | Usabilidad, Fiabilidad |
| Recommendation | Single confirmation dialog component (after UX-002) with consequence text and the object name; prefer soft undo where the API allows it. |
| Estimated effort | S |
| Acceptance criteria | Each listed action requires explicit confirmation; focus lands on the safe button; test per action. |
| Related findings | UX-002, UX-004 |

### UX-008 — Focus indicator relies on a semi-transparent `box-shadow` (contrast and forced-colors risk)

| Field | Value |
| --- | --- |
| Type | Hypothesis |
| Severity | Medium |
| Confidence | Low |
| Evidence | `shared/styles/_base.scss:31-34` (`:focus-visible { outline: none; box-shadow: var(--focus-ring) }`) and `_tokens.scss:37` (`0 0 0 3px rgba(11,92,173,.45)`); composited over white ≈ `#8caed5` → ~2.3:1 against white (estimate, below the 3:1 non-text minimum of WCAG 1.4.11 / 2.4.11 intent); `box-shadow` is not rendered in Windows forced-colors mode and is clipped by `overflow` containers (`.scroll`, `.picker-list`, `sources-page`/`screenings-page` tables). |
| Impact | Keyboard users may not see focus on light surfaces or in high-contrast mode. Needs visual verification. |
| Affected quality attributes | Usabilidad |
| Recommendation | Use an opaque `outline: 2px solid` (+ `outline-offset`) with ≥ 3:1 contrast on both light and the dark sidebar; keep the glow as decoration. |
| Estimated effort | S |
| Acceptance criteria | Manual keyboard pass on light and dark surfaces and in forced-colors mode; contrast ≥ 3:1 measured. |
| Related findings | UX-010 |

### UX-009 — Dates use the default `en-US` locale and four different formats in a Spanish UI

| Field | Value |
| --- | --- |
| Type | Confirmed defect |
| Severity | Low |
| Confidence | High |
| Evidence | No `LOCALE_ID`/`registerLocaleData` (`app.config.ts:8-15`). Formats: `'dd/MM/yyyy, hh:mm a'` (`screenings-page.ts:71`, `executions-page.ts`, `sources-page.ts:121`), `'dd/MM/yyyy HH:mm'` (`screening-detail-page.html:16,231`), `'d/M/yyyy'` (`:216`), `'short'` (`users-page.ts:77`, renders `M/d/yy, h:mm a` in en-US). |
| Impact | Confusing AM/PM vs 24 h and day/month ambiguity for Peru/Colombia users. |
| Affected quality attributes | Usabilidad |
| Recommendation | Register `es-PE`/`es-CO` (or `es`) locale, define two shared formats (date, date-time) and a single `formatDate` helper; confirm the target locale(s). |
| Estimated effort | S |
| Acceptance criteria | All dates in the portal render with one format per type; test with a fixed timestamp. |
| Related findings | UX-020 |

### UX-010 — No skip link, route-change announcements or live-region loading states

| Field | Value |
| --- | --- |
| Type | Confirmed defect (skip link, loading) / Hypothesis (route-change focus) |
| Severity | Medium |
| Confidence | Medium |
| Evidence | `app-shell.ts:14-141`: nav of up to 8 links precedes `<main>` with no skip link and no `id` target (WCAG 2.4.1 Level A); grep `skip-link`, `aria-live`, `.focus(` → 0 hits; loading texts are plain `<p>` (`screenings-page.ts:38`, `sources-page.ts:43`, `tenants-page.ts:~61`, `users-page.ts:50`, `screening-detail-page.html:331`) without `role="status"`; status changes while polling (`screening-detail-page.html:38-45`) are announced only for the info alert. Whether focus moves to the new view after SPA navigation was not tested. |
| Impact | Screen-reader and keyboard users must tab through the sidebar on every page; page changes and loading completion are silent. |
| Affected quality attributes | Usabilidad |
| Recommendation | Add a skip link, `id="main" tabindex="-1"` and move focus/announce the `<h1>` on `NavigationEnd`; wrap loading and result-count messages in `role="status"`. |
| Estimated effort | S |
| Acceptance criteria | Skip link is first tab stop; navigation moves focus/announcement to the page heading; screen-reader test announces "Cargando…"/"N resultados". |
| Related findings | UX-008, UX-011 |

### UX-011 — Clickable table rows and non-semantic interactivity

| Field | Value |
| --- | --- |
| Type | Confirmed defect |
| Severity | Medium |
| Confidence | High |
| Evidence | `integration-page.ts:183` (`<tr (click)="pickTenant(t)">`: no tabindex, role or key handler); `new-screening-page.ts:86` and `tenants-page.ts:147,298` (click-only backdrops); tables lack `<caption>`/`scope` on `<th>` (all pages), complex tables (`sources-page` 12 columns) have no accessible name. |
| Impact | Mouse-only interaction (WCAG 2.1.1) and weaker table navigation for screen readers (1.3.1). |
| Affected quality attributes | Usabilidad |
| Recommendation | Put a real button/link in the row (or make the row action a button), add `<caption class="sr-only">` and `scope="col"`. |
| Estimated effort | S |
| Acceptance criteria | Row action reachable and operable by keyboard; each table exposes a name; axe passes `td-headers`/`scope` rules. |
| Related findings | UX-002, UX-003 |

### UX-012 — Ambiguous link text "Ver" for finding sources

| Field | Value |
| --- | --- |
| Type | Confirmed defect |
| Severity | Low |
| Confidence | Medium |
| Evidence | `screening-detail-page.html:217-219` (`<a [href]="f.url" target="_blank" …>Ver</a>`, new tab with no hint). |
| Impact | Screen-reader link lists show many identical "Ver"; users are not told it opens a new tab (WCAG 2.4.4, G201). |
| Affected quality attributes | Usabilidad |
| Recommendation | Use text such as "Ver nota original (se abre en una pestaña nueva)" or `aria-label` including the finding; same for `integration-page.ts:280` link. |
| Estimated effort | S |
| Acceptance criteria | Link purpose is clear out of context; new-tab behaviour announced. |
| Related findings | UX-011 |

### UX-013 — Responsive behaviour hides data and does not adapt navigation

| Field | Value |
| --- | --- |
| Type | Confirmed (CSS) / Hypothesis (real-device impact) |
| Severity | Medium |
| Confidence | Medium |
| Evidence | `web/src/app/pages/sources/sources-page.ts` hides "Actualizada", "Sujetos" and "Requiere" below **1 500 px** (`.hide-xl` media query at `web/src/app/pages/sources/sources-page.ts:222-226`; columns at `:86-87,121-123`) – common laptop widths (1366–1440) lose information; `.hide-lg` at 1 150 px and `.hide-md` at 800 px (`web/src/app/pages/sources/sources-page.ts:227-236`, `web/src/app/pages/screenings/screenings-page.ts:223-232`, `web/src/app/pages/executions/executions-page.ts:254-263`); tables use `white-space: nowrap` with horizontal scroll and a sticky actions column (`screenings-page.ts:129-169`); shell at ≤ 700 px simply stacks the 248 px sidebar content above `<main>` with all nav items and a static position (`app-shell.ts:336-344`) – no collapse/menu button; fixed `max-width: 1680px` main. No evidence of a mobile requirement in the shared context. |
| Impact | Users on 13–14" laptops cannot see cache/requirement columns; on phones the nav takes the whole first screen. Real impact depends on the *[Pendiente]* device targets. |
| Affected quality attributes | Usabilidad |
| Recommendation | Define target breakpoints/devices with the business; move secondary columns to a row-expand/detail view instead of hiding; collapse the sidebar into a toggle below ~900 px. |
| Estimated effort | M |
| Acceptance criteria | Agreed viewport matrix (e.g. 360, 768, 1024, 1366, 1920) passes a manual check; no information silently lost; reflow at 320 px CSS (WCAG 1.4.10) for non-table content. |
| Related findings | UX-014 |

### UX-014 — No shared UI kit: duplicated styles/logic, hard-coded values and oversized components

| Field | Value |
| --- | --- |
| Type | Confirmed defect (technical debt) |
| Severity | Medium |
| Confidence | High |
| Evidence | Table card/pager/icon-button/toolbar CSS repeated in `screenings-page.ts:103-233`, `web/src/app/pages/executions/executions-page.ts:139-263` (`.toolbar` at 140, `.icon-btn` at 199, `.pager` at 230), `web/src/app/pages/sources/sources-page.ts:216-467` (`.toolbar` 348, `.icon-btn` 260, `.pager` 444), `web/src/app/pages/tenants/tenants-page.ts:440-920` (`.toolbar` 453, `.icon-btn` 523, `.pager` 548); duplicated picker CSS (`.picker`…`.picker-empty`, same class names) at `web/src/app/pages/new-screening/new-screening-page.ts:168-314` and `web/src/app/pages/tenants/tenants-page.ts:756-872`, with duplicated picker markup at `new-screening-page.ts:103-105` and `tenants-page.ts:315-320`; `users-page.ts` has no `styles` (unstyled table/toolbar); `.alert.warn` only in `screening-detail-page.scss:91-97`; raw hex colours in components (see Section 4); pager logic duplicated in 3 pages (`rangeLabel`, `go`); components of 726–1 253 lines with inline templates (`tenants-page.ts`, `sources-page.ts`, `integration-page.ts`); `table.grid` global vs local `table` styles. |
| Impact | Inconsistent look between pages (e.g. users page vs tenants), slow and risky change, fixes (a11y) must be repeated N times; hard for LLM-assisted development to stay consistent (maintainability criterion 1/4). |
| Affected quality attributes | Mantenibilidad, Usabilidad |
| Recommendation | Create `shared/ui` (Button, IconButton, Badge, Alert, DataTable+Pager, Field, Dialog/Drawer, SourcePicker, EmptyState) driven by tokens; split large pages into container + presentational components with separate `.html/.scss`; add lint rule/test forbidding raw colours outside tokens. |
| Estimated effort | L |
| Acceptance criteria | A single implementation of each pattern; no raw hex in page styles; `tenants-page` < ~400 lines per file; visual regression snapshots unchanged. |
| Related findings | UX-002, UX-015, UX-019 |

### UX-015 — Business and presentation logic mixed; no data layer; client-side paging

| Field | Value |
| --- | --- |
| Type | Potential risk |
| Severity | Low |
| Confidence | Medium |
| Evidence | Pages call `RadarApi` directly and own filtering/sorting/paging of the whole source catalogue in memory (`web/src/app/pages/sources/sources-page.ts:511-540`: `categories`, `filtered`, sort, `pageRows`, `rangeLabel` computed signals); `integration-page.ts:600-720` builds API/webhook samples in the component; `app-shell.ts:368-395` fetches projects and maps DTOs; Promise + `.catch(() => undefined)` swallowing patterns (`app-shell.ts:372-373, 392-393`); no `HttpResource`/caching so each navigation refetches `sources`, `risk-categories`, etc. |
| Impact | Harder to test and reuse; stale/duplicated requests; behaviour at larger catalogues unknown (40 sources today – acceptable). |
| Affected quality attributes | Mantenibilidad, Eficiencia |
| Recommendation | Move derivations to services/pure functions, use `httpResource`/signals-based resources with caching for catalogue data, keep pages declarative. No urgency at the current size. |
| Estimated effort | M |
| Acceptance criteria | Page components contain no payload-building or DTO-mapping logic; catalogue requests are deduplicated; unit tests cover the extracted functions. |
| Related findings | UX-014, UX-023 |

### UX-016 — Admin lists silently truncated at 100 records

| Field | Value |
| --- | --- |
| Type | Potential risk |
| Severity | Medium |
| Confidence | Medium |
| Evidence | `radar-api.ts:100-106,176-179`: `adminTenants()`/`adminApplications()` request `size=100` and return only `.content`; page metadata is discarded. Used for client lists, execution filters and the shell's dev project list (`app-shell.ts:377-392`). Server `Pagination` limits not verified (see API specialist). |
| Impact | The product is meant to scale to many clients/applications; beyond 100 the portal would silently hide clients and filter options, with no message. |
| Affected quality attributes | Usabilidad, Fiabilidad |
| Recommendation | Honour `page.hasNext` (load all pages or server-side search/pagination) and show a truncation warning at minimum. |
| Estimated effort | S |
| Acceptance criteria | Test with > 100 mocked tenants shows all (or an explicit "mostrando 100 de N"). |
| Related findings | UX-015 |

### UX-017 — Error handling is inconsistent: raw messages, no retry, swallowed failures

| Field | Value |
| --- | --- |
| Type | Confirmed defect (retry/swallow) / Hypothesis (message quality) |
| Severity | Medium |
| Confidence | Medium |
| Evidence | `radar-api.ts:182-188` (`errorMessage` shows server `detail`/`title` or `Error {status}: {statusText}`; no mapping for 401/403/409/429/5xx, no `traceId` surfaced although API returns `application/problem+json` with `traceId` per the shared context); `auth.service.ts:83-86` and `app-shell.ts:129-130` say "Intenta de nuevo" without any retry control; silent `catch(() => undefined/[])` in `app-shell.ts:372-373,392-393`, `sources-page.ts:755`, `screening-detail-page.ts:99-102`; `screening-detail-page.html:160-162` prints `errorMessage ?? errorCode` raw; no global HTTP error interceptor or 401 re-login path besides MSAL silent token. |
| Impact | Users get technical or empty failure states; support cannot correlate errors (`traceId` unused); the criterion "motivo de cada Skipped/Failed" is only as good as the raw backend text. |
| Affected quality attributes | Usabilidad, Fiabilidad |
| Recommendation | Central error mapper (status/`code` → Spanish message + `traceId` "Código de soporte"), retry button on load failures, and explicit handling of 401/403/429. Map `errorCode` to user-facing reasons (shared catalogue with the API). |
| Estimated effort | M |
| Acceptance criteria | Each failure state offers retry or next step; `traceId` shown/copyable; test table of status → message. |
| Related findings | UX-005, UX-025 |

### UX-018 — `@angular/cdk` is declared but unused

| Field | Value |
| --- | --- |
| Type | Confirmed defect (dependency hygiene) |
| Severity | Low |
| Confidence | High |
| Evidence | `web/package.json:14`; lock `pnpm-lock.yaml:143` (22.3.0); grep `angular/cdk` in `web/src` → none. The shared context says the portal "usa `@angular/cdk`". |
| Impact | Dead dependency (supply-chain surface, no benefit) while the missing behaviours (UX-002/003) are exactly what CDK provides. |
| Affected quality attributes | Mantenibilidad, Seguridad |
| Recommendation | Either adopt CDK per UX-019 or remove it. |
| Estimated effort | S |
| Acceptance criteria | CDK imported by the shared UI kit, or removed from `package.json` and lock. |
| Related findings | UX-019 |

### UX-019 — Adopt a shared component foundation (decision required)

| Field | Value |
| --- | --- |
| Type | Recommendation |
| Severity | Medium |
| Confidence | Medium |
| Evidence | `@angular/cdk` declared but not used: `web/package.json:19` (no `@angular/cdk` import found by grep over `web/src/app`); hand-rolled dialogs without CDK `a11y`/`overlay`: `web/src/app/pages/sources/sources-page.ts:186` and `web/src/app/pages/tenants/tenants-page.ts:148`; duplicated table/pager/icon-button CSS: `web/src/app/pages/screenings/screenings-page.ts:170,199` and `web/src/app/pages/executions/executions-page.ts:199,230`; duplicated picker CSS: `web/src/app/pages/new-screening/new-screening-page.ts:168` and `web/src/app/pages/tenants/tenants-page.ts:756`. Library choice itself rests on the Section 5 matrix, which was not verified online (hence Medium confidence). |
| Impact | Without a decision, accessibility and consistency fixes are repeated per page and diverge from iHub AI. |
| Affected quality attributes | Mantenibilidad, Usabilidad, Compatibilidad |
| Recommendation | Follow the Section 5 order: confirm the EY/iHub AI DS; else CDK-based in-repo kit with existing tokens; evaluate Angular Aria; Material only for gaps. Record as an ADR in `docs/adr`. Verify licences/advisories/Angular 22 support before adoption. |
| Estimated effort | L |
| Acceptance criteria | ADR accepted; kit published in `web/src/app/shared/ui` with docs and tests; pages migrated incrementally. |
| Related findings | UX-002, UX-003, UX-014, UX-018 |

### UX-020 — Language handling: hard-coded Spanish, raw backend values and mixed naming in the UI

| Field | Value |
| --- | --- |
| Type | Potential risk |
| Severity | Low |
| Confidence | Medium |
| Evidence | Hard-coded Spanish strings in templates, e.g. `web/src/app/pages/sources/sources-page.ts:18`, `web/src/app/pages/screenings/screenings-page.ts:17`, `web/src/app/pages/new-screening/new-screening-page.ts:17`; no i18n: grep for `localize`, `LOCALE_ID` over `web/src/app` returned 0 hits and `@angular/localize` is not in `web/package.json`; raw technical values displayed: `source.code` (`web/src/app/pages/sources/sources-page.ts:103,187`), `executionProfile` (`web/src/app/pages/sources/sources-page.ts:119`, `web/src/app/pages/screening-detail/screening-detail-page.html:236`), `step.name` (`web/src/app/pages/screening-detail/screening-detail-page.html:254`), `search.errorCode` (`web/src/app/pages/screening-detail/screening-detail-page.html:161`); route paths in Spanish vs English API/identifiers (`app.routes.ts:4-47`); `REQUIREMENT_FIELD` and `labels.ts` cover only some enums (`labels.ts:85-89`). |
| Impact | Pending business decision on languages (Peru/Colombia/EY global); adding English later is costly; inconsistent presentation of enums. |
| Affected quality attributes | Usabilidad, Compatibilidad |
| Recommendation | Decide UI language(s); centralise labels (and consider Angular i18n); map all backend enums/codes through label tables with a safe fallback. |
| Estimated effort | M |
| Acceptance criteria | Every enum shown to users has a label entry (test enumerating `radar.models.ts` unions). |
| Related findings | UX-009 |

### UX-021 — Integration page: dead `/swagger` link and hand-maintained endpoint table

| Field | Value |
| --- | --- |
| Type | Confirmed defect |
| Severity | Low |
| Confidence | Medium |
| Evidence | `integration-page.ts:280` uses absolute `href="/swagger"` (ignores `<base href>` such as `/radar/`); `nginx.conf.template:10-29` proxies only `/api/`, so `/swagger` falls to `try_files … /index.html` and the SPA wildcard route redirects to `/buscar` (`app.routes.ts:49`); endpoint/permission table hard-coded (`integration-page.ts:23-72`) and can drift from OpenAPI; shows `permission` labels differing from the API role names. Whether Swagger is enabled in QA was not verified. |
| Impact | Integrators land on the portal instead of API docs; documentation drift as the API evolves. |
| Affected quality attributes | Compatibilidad, Usabilidad |
| Recommendation | Link to the real OpenAPI URL (configurable), or proxy it; generate or validate the endpoint list from the OpenAPI document. |
| Estimated effort | S |
| Acceptance criteria | Link opens the API docs in QA; CI check fails if the table drifts from OpenAPI. |
| Related findings | — |

### UX-022 — nginx serves the portal without security headers or CSP

| Field | Value |
| --- | --- |
| Type | Potential risk |
| Severity | Low |
| Confidence | Medium |
| Evidence | `web/nginx.conf.template:1-30`: no `Content-Security-Policy`, `X-Content-Type-Options`, `Referrer-Policy`, `frame-ancestors`; `index.html` has no cache directive; `sub_filter` injects `${RADAR_BASE_HREF}` unescaped (operator-controlled). A TLS/headers layer may exist in the upstream proxy (not inspected). |
| Impact | Weaker defence against XSS/clickjacking for a portal holding Entra tokens in `sessionStorage`. Owned by the security specialist; listed for UX/frontend completeness. |
| Affected quality attributes | Seguridad |
| Recommendation | Add CSP (allow `login.microsoftonline.com`, API origin), `nosniff`, `Referrer-Policy`, `frame-ancestors 'none'`, `no-cache` for `index.html`. Verify with the SEC specialist. |
| Estimated effort | S |
| Acceptance criteria | Response headers present in QA; app works with the CSP (no console violations). |
| Related findings | SEC (coordinator to cross-link) |

### UX-023 — Thin front-end test coverage and no accessibility automation

| Field | Value |
| --- | --- |
| Type | Potential risk |
| Severity | Medium |
| Confidence | High |
| Evidence | 7 spec files / 24 `it()` (`web/src/**/*.spec.ts`); no specs for `app-shell`, `auth.service`, `sources-page`, `executions-page`, `users-page`, `integration-page`, `screenings-page`; no axe/Playwright/e2e config in `package.json:24-38` or `angular.json`; CI runs the reusable `node-verify` (not inspected, `.github/workflows/ci.yml`). |
| Impact | The riskiest logic (auth init, role gating, source management, polling) is untested; accessibility regressions can't be detected. |
| Affected quality attributes | Mantenibilidad, Usabilidad |
| Recommendation | Add tests for auth/guard/polling/error mapping; add axe checks to component tests; consider a small Playwright smoke + axe suite in CI (integration tests must not be excluded from CI, per team policy). |
| Estimated effort | M |
| Acceptance criteria | Coverage target agreed *[Pendiente]*; axe check on every page component; CI fails on new violations. |
| Related findings | UX-015, UX-002 |

### UX-024 — Results presentation hides severity and omits finding data

| Field | Value |
| --- | --- |
| Type | Confirmed (omitted fields) / Hypothesis (information-architecture impact) |
| Severity | Medium |
| Confidence | Medium |
| Evidence | `screening-detail-page.html:141-232`: each source is a collapsed `<details class="source">` (closed by default), ordered as the API returns; no sort/filter by severity, no overall summary beyond one risk badge (`:21-25`); `Finding` fields `amount`, `matchedDocument`, `relevance`, `classifierVersion`, `score` (partly) are never rendered (`radar.models.ts:176-190`); summary table (`:47-90`) only shows counts, not severity. |
| Impact | Analysts may need to open dozens of panels to find the highest-risk hit; data useful for adjudication (document matched, amount, relevance) is invisible. Real effect on task time needs user testing. |
| Affected quality attributes | Usabilidad |
| Recommendation | Add a prioritised findings overview (severity-sorted, filter by source/category), auto-open sources with High/Critical findings, and surface matched document/amount/relevance. Validate with 3–5 EY Forensic users. |
| Estimated effort | M |
| Acceptance criteria | Task test: time to locate highest-severity finding; all documented finding fields visible or intentionally omitted (documented). |
| Related findings | UX-001 |

### UX-025 — First-load experience: redirect in app initializer and generic failure

| Field | Value |
| --- | --- |
| Type | Hypothesis |
| Severity | Low |
| Confidence | Low |
| Evidence | `auth.service.ts:22-52` awaits `loginRedirect` inside `provideAppInitializer` (`app.config.ts:11`); the `<app-root>` is empty until bootstrap completes; missing `config.json` shows only "Radar no tiene configurado el inicio de sesión" (`auth.service.ts:28`). |
| Impact | Blank white page during sign-in redirect/init on slow networks. |
| Affected quality attributes | Usabilidad |
| Recommendation | Static splash/spinner in `index.html`; actionable config error with support contact. Verify in a browser. |
| Estimated effort | S |
| Acceptance criteria | Visible loading feedback within 100 ms of document load. |
| Related findings | UX-017 |

### UX-026 — Documentation inconsistencies about the portal

| Field | Value |
| --- | --- |
| Type | Confirmed defect |
| Severity | Low |
| Confidence | High |
| Evidence | `README.md:13` ("Todavía no hay portal") vs. `web/` and `README.md:713` ("cinco pantallas") vs. eight screens in `app.routes.ts:6-47` (Nueva búsqueda, Resultados, Detalle, Fuentes, Historial, Clientes y fuentes, Integración, Usuarios). |
| Impact | Misleads contributors and agents. |
| Affected quality attributes | Mantenibilidad |
| Recommendation | Update README; list screens by role. |
| Estimated effort | S |
| Acceptance criteria | README matches routes. |
| Related findings | — |

### UX-027 — Context switcher (project/client) is not keyboard/screen-reader complete and discards work

| Field | Value |
| --- | --- |
| Type | Confirmed defect (a11y) / Potential risk (data loss) |
| Severity | Medium |
| Confidence | Medium |
| Evidence | `app-shell.ts:24-66`: no Escape/outside click/focus management, selecting a project does not close the panel (`:47`), items have no `aria-current`/`aria-pressed`, `aria-haspopup="true"`; `app-shell.ts:132-134` re-creates the router outlet on every context change (`@for (key of [context()]; track key)`) so an unsaved search form, picker selection or edit drawer is lost without warning. |
| Impact | Keyboard users can't reliably change client; accidental click drops in-progress work. Wrong-client searches are costly in a multi-tenant forensic tool. |
| Affected quality attributes | Usabilidad, Seguridad |
| Recommendation | Rebuild as a CDK menu/select, confirm when the current page is dirty, and show the active client prominently (UX-028). |
| Estimated effort | M |
| Acceptance criteria | Fully keyboard operable; dirty pages prompt before switching. |
| Related findings | UX-002, UX-028 |

### UX-028 — Active client is only visible in the sidebar

| Field | Value |
| --- | --- |
| Type | Hypothesis |
| Severity | Low |
| Confidence | Low |
| Evidence | Page headers say "tu cliente" without a name (`web/src/app/pages/screenings/screenings-page.ts:17`, `web/src/app/pages/new-screening/new-screening-page.ts:17`, `web/src/app/pages/sources/sources-page.ts:18`); the name is in the 13 px context button (`app-shell.ts:34-37`), hidden in the stacked mobile layout until scrolled. |
| Impact | Risk of searching/configuring for the wrong client when users alternate between several. Needs user observation. |
| Affected quality attributes | Usabilidad, Seguridad |
| Recommendation | Show "Cliente: X (Proyecto Y)" in page headers or a persistent top bar. |
| Estimated effort | S |
| Acceptance criteria | Client name visible on every client-scoped page. |
| Related findings | UX-027 |

### UX-029 — Typography: font not loaded, small px sizes

| Field | Value |
| --- | --- |
| Type | Confirmed defect (font) / Recommendation |
| Severity | Low |
| Confidence | Medium |
| Evidence | `_tokens.scss:40` lists `'Inter'` first, but `index.html:1-13` and `angular.json` styles load no font (no `@font-face`, no link) → falls back to `Segoe UI`/system fonts; sizes mostly in `px` (14 px base, 11–13 px for labels/hints/badges: `app-shell.ts:245-250,322-329`, `_base.scss:106-109,140-145`). EY corporate typeface requirements: *[Pendiente]*. |
| Impact | Rendering differs per OS; small text hampers density/readability; px sizes ignore user font-size settings. |
| Affected quality attributes | Usabilidad |
| Recommendation | Confirm the corporate typeface and self-host it (no external font CDN without approval); move to a `rem` type scale with minimum 12 px for secondary text. |
| Estimated effort | S |
| Acceptance criteria | Documented type scale; fonts delivered from the app; text scales with browser settings. |
| Related findings | UX-014 |

---

## 7. Proposed visual and interaction principles

(Proposals, to be validated with the EY brand owner; no branding changes are implied.)

1. **Respect the EY identity already in use:** EY Yellow accent on dark neutral chrome; confirm the official palette/typeface before any change. Use yellow as an accent/active state, never as the only text-bearing surface other than dark-ink buttons.
2. **Tokens first:** every colour, space, radius, shadow and type size comes from tokens; no raw values in components.
3. **Status is text + tone:** keep the tone maps (`labels.ts`); never rely on colour alone; add icons for High/Critical severity.
4. **Clarity of context:** always show project + client; make destructive/high-impact actions explicit and confirmed.
5. **Keyboard parity:** every interactive element reachable and operable by keyboard; visible opaque focus; logical focus order; skip link.
6. **Progressive density:** show the essential columns, put secondary data in expandable rows; avoid hiding data purely by viewport.
7. **Feedback:** consistent loading, empty, error (with retry and support code) and success states using live regions.
8. **Findings-first results:** severity-sorted, evidence one click away, source status and failure reasons explained in plain language.
9. **Motion:** none today; if added, subtle, ≤ 200 ms, honouring `prefers-reduced-motion`.
10. **Content:** one language per UI (or full i18n), one date format, plain-language messages instead of raw codes.

---

## 8. Prioritised frontend modernisation roadmap

| Phase | Items | Findings | Effort |
| --- | --- | --- | --- |
| **0 — Quick wins (≤ 1 week)** | Evidence download; skip link + focus/announce on navigation + `role="status"` loading; opaque focus ring; admin route guard + hide admin actions for Operators; fix polling stop/back-off; reuse idempotency key; truncation warning at 100; locale/date formatter; fix `/swagger` link; README fix | UX-001, 010, 008, 004, 005, 006, 016, 009, 021, 026 | S–M |
| **1 — Foundations (2–4 weeks)** | Decide library (ADR); CDK-based `Dialog/Drawer/Menu/Listbox/Tabs`; confirmation dialog; error mapper + retry + `traceId`; unit/a11y tests for new kit | UX-002, 003, 007, 017, 018, 019, 023, 027 | M–L |
| **2 — Consolidation (1–2 months)** | Shared UI kit (table/pager/field/badge/alert/picker); split large pages; remove raw hex; data layer/resources; responsive navigation and column strategy; typography | UX-011, 012, 013, 014, 015, 029 | L |
| **3 — Experience (needs research)** | Findings-first results; client-context banner; first-load/splash; i18n decision; user testing; CSP/headers with SEC | UX-020, 022, 024, 025, 028 | M |

Dependencies: library decision (UX-019) precedes UX-002/003/007/014/027; UX-023 (tests) should start in Phase 0–1 to protect refactors. Do not start Phase 2 before the EY/iHub AI design-system question is answered.

---

## 9. Verifiable by code vs. requires runtime or user research

| Needs the running app / assistive tech | Needs user research |
| --- | --- |
| UX-008 focus visibility/contrast and forced-colors; UX-010 focus after route change; UX-013 real layouts at target viewports; UX-025 first-load; screen-reader behaviour of UX-002/003 | UX-024 results task efficiency; UX-028 wrong-client risk; UX-013 device targets; UX-020 language/locale needs |

Everything else above is directly evidenced in code.

---

## 10. Findings summary

| Severity | Count | IDs |
| --- | --- | --- |
| Critical | 0 | — |
| High | 2 | UX-001, UX-002 |
| Medium | 15 | UX-003, 004, 005, 007, 008, 010, 011, 013, 014, 016, 017, 019, 023, 024, 027 |
| Low | 12 | UX-006, 009, 012, 015, 018, 020, 021, 022, 025, 026, 028, 029 |
| **Total** | **29** | |

By type: Confirmed defect 17 (incl. mixed), Potential risk 6, Hypothesis 4, Recommendation 1 (approximate; mixed-type findings are counted by their primary type).

---

## 11. Areas not inspected and limitations

- **Not run:** the app was not built, served or tested; no browser, screen-reader, axe or Lighthouse checks; contrast figures are hand-computed estimates.
- **Not available:** no EY corporate design system, brand guidelines or `fv-integrity-ai-web` source was provided or inspected; conformity with them is unverified. iHub AI visual parity not assessed.
- **Component library data** (maintenance, advisories, licences, Angular 22 compatibility of Angular Aria/Material/others) was **not** verified online; the matrix is directional and must be checked against official sources and EY's approved-dependency policy.
- **Not read in full:** `tenants-page.ts` lines ~330-355 and 385-1165 (logic/CSS skimmed via targeted reads and greps), `sources-page.ts` lines ~260-620 (CSS and sort/filter logic), `integration-page.ts` lines 330-726 (CSS and sample builders), `executions-page.ts` script section, `pnpm-lock.yaml` (only targeted greps), spec files (counted, not reviewed).
- **Not inspected:** API behaviour (pagination limits, `problem+json` shape, `Sources.Manage` enforcement), reusable CI workflows (`node-verify`), QA reverse proxy/headers, Entra app registration, real data volumes, browser support matrix, mobile requirements, and the `.pptx`. Findings that rely on these are labelled Potential risk/Hypothesis.
- **Overlaps for consolidation:** UX-022 ↔ SEC (headers/CSP); UX-016/017/021 ↔ API (pagination, problem+json, OpenAPI); UX-023 ↔ CODE (tests).
