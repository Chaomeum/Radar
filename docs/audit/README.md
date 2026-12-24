# Technical audit and remediation

Static technical audit of Integrity Radar at commit `20705f1` and the backlog to remediate it.

| File | Content |
| --- | --- |
| [`99-consolidated-report.md`](99-consolidated-report.md) | Executive summary, quality assessment, de-duplicated register (§6.3), roadmap (§8), decisions (§9), testing strategy (§10) |
| [`backlog.md`](backlog.md) | Work packages (WP) with owner, phase, dependencies, decisions and status |
| [`ARCH-report.md`](ARCH-report.md), [`CODE-report.md`](CODE-report.md), [`API-report.md`](API-report.md), [`UX-report.md`](UX-report.md), [`SEC-report.md`](SEC-report.md), [`PERF-report.md`](PERF-report.md) | Findings by area with evidence (`path:line`), recommendation and acceptance criteria |
| [`00-inventory.md`](00-inventory.md) | Repository inventory used by the audit |

## Who does what

| Owner | GitHub | Work packages |
| --- | --- | --- |
| Jhon Galvez | @20230297716_EYGS | Identity & delivery: Entra ID login, authorization scope, CI/CD, images, deployment (WP-01 … WP-11) |
| Patrick Minan | @20230167339_EYGS | Application: API, worker, sources, contracts, Python worker code, portal (WP-12 … WP-31) |

Each WP is a GitHub issue labelled `audit`, assigned to its owner, with the phase (`P0`…`P4`) and `needs-decision`
when a `D-N` is still open. Your queue: `gh issue list --label audit --assignee @me`.

## How we work

1. **Pick your next issue**: assigned to you, lowest phase first, dependencies done, no `needs-decision` label.
2. **Branch from fresh trunk**: `git fetch origin; git switch -c <type>/wp-NN-<slug> origin/main`
   (e.g. `fix/wp-13-ssrf-webhooks`). The branch lives 1–2 days at most.
3. **Delegate to the Copilot agent** in your tool of choice (Copilot desktop app, VS Code, CLI, or assign the issue to
   the Copilot cloud agent): *"Use the fix-audit-finding skill for WP-NN (issue #N)."* The agent reads the findings,
   writes failing tests, fixes, runs the `verify-radar` skill and fills in the PR template.
4. **Review the PR** against the acceptance criteria and the verification evidence. Large WPs ship as several small
   PRs (`Refs #N`, the last one `Closes #N`); each must be safe to deploy. Collision files need the other owner's review.
5. **Squash merge to `main`**: CD deploys to QA. Set the WP to `Done` when its last PR merges and update the behaviour
   map in `verify-radar` if behaviour changed.

We follow trunk-based development: one trunk (`main`), short-lived branches, unfinished behaviour behind options that
default to off, expand/contract for schema and contract changes. Full rules in `.github/copilot-instructions.md`
("Branching and merging").

Decisions (`D-N`) are taken by people. Record the outcome in the backlog's Decisions table (and an ADR when it shapes
the architecture) before the dependent WP starts.

The agent configuration lives in `.github/copilot-instructions.md`, `.github/instructions/` (per path) and
`.github/skills/` (`fix-audit-finding`, `verify-radar`).
