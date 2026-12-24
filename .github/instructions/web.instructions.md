---
applyTo: "web/**"
---

# Angular portal

- Angular standalone components with signals; feature folders under `web/src/app/{core,entities,pages,shared,widgets}`.
- Package manager is pnpm (`packageManager` in `web/package.json`). Commands from `web/`: `pnpm start` (port 4300),
  `pnpm test -- --watch=false`, `pnpm build`.
- Formatting: Prettier (`web/.prettierrc`: width 100, single quotes). Run `pnpm exec prettier --check <files>` on touched files.
- Use design tokens from `web/src/app/styles/_tokens.scss`; no hard-coded colours or spacing.
- Overlays (dialogs, drawers, menus) use `@angular/cdk` (dialog, overlay, a11y) for focus trap, Escape and focus
  restore (audit UX-002). Interactive elements are native `button`/`a`, never clickable `div`/`tr`.
- Target WCAG 2.2 AA: labels, visible focus, live regions for async state, everything reachable by keyboard.
- UI text is Spanish. Show user-facing messages, never raw backend codes or exceptions.
- Calls go through `web/src/app/core/api`; DTOs must match the API contract (audit API-013). Keep the same
  `Idempotency-Key` across retries of one user action (audit UX-006).
- Role checks in the UI are UX only; the API enforces authorization. Admin pages still get route guards (audit UX-004).
- Add or update a `*.spec.ts` for every behaviour change.
