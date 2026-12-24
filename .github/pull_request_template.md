## What and why

<!-- One or two sentences. Title follows conventional commits, e.g. `fix(api): block private webhook targets`. -->

## Audit items

- Work package: WP-NN — Closes # <!-- or "Refs #" if more PRs follow for this WP -->
- Findings closed: <!-- e.g. SEC-002 (+API-001) -->
- Findings partially addressed / follow-ups:

## Acceptance criteria

<!-- Copy the criteria from docs/audit/<AREA>-report.md and state how each was proven. -->

- [ ] … — proven by …

## Verification

<!-- Output of the verify-radar skill: commands with pass/fail counts, behaviours driven and observed results. -->

- [ ] `dotnet build Radar.slnx` / `dotnet test Radar.slnx`
- [ ] Integration tests (Testcontainers)
- [ ] Web: `pnpm test -- --watch=false`, `pnpm build`
- [ ] Python: `pytest`
- Not verified (and why):

## Checklist

- [ ] Tests added first and failing before the fix
- [ ] No secrets, IDs, connection strings or internal host values in code, config, docs or this PR
- [ ] Contracts backward compatible (or versioning decision linked); TS/Python mirrors updated
- [ ] README.md / CHANGELOG.md updated if behaviour, endpoints or configuration changed
- [ ] `docs/audit/backlog.md` status updated

## Risks and rollout

<!-- Migration, config or deployment steps; collision files touched; anything the other owner must review.
     Every merge to main deploys to QA: is unfinished behaviour behind an option that defaults to off? -->

- [ ] Safe to deploy to QA as soon as it merges
