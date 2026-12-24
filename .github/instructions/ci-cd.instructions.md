---
applyTo: ".github/workflows/**,**/Dockerfile,compose.yaml,web/nginx.conf.template,scripts/**"
---

# CI/CD, images and scripts

- CI reuses `ey-org/fv-repository-workflow` workflows pinned by commit SHA. Keep actions and reusable workflows
  pinned by SHA with a version comment.
- Never exclude integration tests from CI (no `Category!=Integration`-style filters); they run with Testcontainers
  on the runner.
- Release images must pass the blocking Trivy scan (HIGH/CRITICAL with a fix). Final Dockerfile stages upgrade OS
  packages for that reason; keep that step. Never add a branch or flag that skips the scan (audit SEC-009).
- Environment values come from the GitHub environment secrets `APP_ENV_API`, `APP_ENV_WORKER` and `APP_ENV_WEB`;
  never hard-code them, echo them or write them to artifacts.
- QA must not run with `ASPNETCORE_ENVIRONMENT=Development` (audit SEC-001).
- PowerShell scripts: UTF-8 with BOM, compatible with Windows PowerShell 5.1 and PowerShell 7.
- PR titles follow conventional commits (`.github/workflows/pr-title.yml`).
