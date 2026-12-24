---
applyTo: "src/Radar.Api/Resources/Db/Migration/**"
---

# Database migrations

- Add a new embedded script; never edit or rename an applied one.
- Name: `V{yyyyMMddHHmmss}__lower_snake_case.sql`, timestamp later than every existing script.
- Tables only in schema `radar`, never `dbo`; the only other schema is `reporting`, for the versioned Power BI views
  `reporting.v{n}_*` (never edit a published version, add `v{n+1}`). lower_snake_case names; no table named after a
  source (source detail goes in payload/findings). `MigrationScriptsTests` enforces this.
- New source = one row in `radar.sources` plus the `ISourceScraper` registered in `AddRadarSources` (README "Agregar una fuente").
- No credentials, tokens or environment-specific values in seed data (audit SEC-004). Seeds meant only for local
  development must not run in QA/production (audit SEC-014).
- When behaviour depends on the schema, add an integration test against SQL Server via Testcontainers.
