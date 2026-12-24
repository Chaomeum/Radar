---
name: fix-audit-finding
description: Remediate one work package (WP-NN) or finding (e.g. SEC-002) from the Integrity Radar technical audit in docs/audit. Use when asked to fix, implement or close an audit item. Reads the finding, writes a failing test, makes the smallest complete fix, verifies, and prepares the PR.
---

# Fix an audit finding

The audit is the spec. Each finding in `docs/audit/<AREA>-report.md` has evidence, impact, a recommendation and
**acceptance criteria — those are the definition of done**. Do not redesign beyond them.

## 1. Load the work

1. Find the item in `docs/audit/backlog.md` (findings, owner, dependencies, decisions, collision notes) and its GitHub
   issue (`gh issue list --label audit --search "WP-NN"`).
2. Stop and ask the user if: a dependency WP is not done, a listed decision `D-N` is open
   (`docs/audit/99-consolidated-report.md` §9, label `needs-decision`), or the WP is assigned to someone else.
3. Read each finding in full in its report (search the heading `### <ID>`). Duplicates listed in the consolidated
   register (§6.1/§6.3) are closed by the same change.
4. Audit evidence is from commit `20705f1`. Open every cited `path:line` in the current code and confirm the problem
   still exists. If it is already fixed, report that and mark the item instead of changing code.

## 2. Plan briefly

Write a short plan in the chat: files to change, tests to add, acceptance criteria → how each is proven. List
callers and contracts affected. Prefer reusing existing code (e.g. `PublicAddressPolicy`, `RadarPolicies`,
`TimeProvider`) over new abstractions. No new dependency without asking.

If the change is more than about a day of review-sized work, split it into a sequence of PRs that each leave `main`
releasable (every merge deploys to QA). Unfinished behaviour goes behind an option that defaults to off.

Branch from fresh trunk: `git fetch origin; git switch -c <type>/wp-NN-<slug> origin/main`.

## 3. Test first

Add tests that fail on current code and express the acceptance criteria:
unit tests in `tests/Radar.UnitTests/<Area>/`, integration tests with Testcontainers for DB/Kafka/outbox behaviour,
`*.spec.ts` for the portal, `pytest` for the Python worker. Run them and see them fail for the right reason.

## 4. Fix

Smallest complete change that makes the tests pass. Fix the root cause in shared code once, update every caller.
Keep architecture rules, contracts and repo conventions (`.github/copilot-instructions.md`). Contract changes stay
backward compatible unless the WP says otherwise.

## 5. Verify

Use the `verify-radar` skill. All relevant checks pass, and the targeted behaviour is exercised.

## 6. Document and hand off

- Update README.md (Spanish) and CHANGELOG.md `[Unreleased]` when behaviour, endpoints or configuration change.
- In `docs/audit/backlog.md`, set the WP status to `In progress` (intermediate PR) or `In review` (last PR).
- Rebase on `origin/main` before opening the PR.
- Prepare the PR with `.github/pull_request_template.md`: conventional title, `Closes #<issue>` on the last PR of the
  WP (`Refs #<issue>` before that), findings closed, acceptance-criteria checklist with how each was proven,
  verification evidence, risks and follow-ups.
- Do not merge, deploy, rotate secrets or change GitHub settings; those are human steps.

## Guardrails

- Never write secrets, tenant/client/object IDs, connection strings or internal host values anywhere.
- Never exclude or skip tests to get green; never weaken an architecture rule.
- If the fix needs a file listed under **Collision files** in the backlog, keep the change minimal there and
  mention it in the PR so the other owner can review.
