---
applyTo: "src/**/*.cs,tests/**/*.cs,**/*.csproj,Directory.*.props"
---

# .NET code

- Target `net10.0`; `Nullable`, `ImplicitUsings` and `TreatWarningsAsErrors` are on. Fix warnings, do not suppress them.
- Package versions live only in `Directory.Packages.props` (central package management). Do not add a package for a few lines of code.
- Every new type: own file named like the type, file-scoped namespace, XML `<summary>`. Never add entries to
  `tests/Radar.ArchitectureTests/Architecture/FileLayoutKnown.txt`; remove entries when you split a file.
- Respect the dependency direction checked by `ProjectDependencyTests`: Contracts → nothing; Sources not on
  Execution/hosts; Api not on Sources/Execution/Worker; Worker not on Api. Only Api touches the DB; only messaging
  adapters touch Kafka; only evidence adapters touch Blob; only Sources drive the browser (`InfrastructureTests`).
- Controllers: `[ApiController]`, route under `api/v{version}`, `[Authorize(Policy = RadarPolicies.X)]`,
  `[TenantScoped]` unless the controller is EY administration (`Radar.Api.Admin`). Errors as problem details.
- Inject `TimeProvider` for time and pass `CancellationToken` through. Classes are `sealed`.
- Outbound HTTP to user- or admin-supplied URLs must go through the public-address check
  (`src/Radar.Sources/Web/PublicAddressPolicy.cs`) — see audit SEC-002/SEC-003.
- Tests: xUnit + `Assert`, `snake_case` behaviour names, one class per file under the matching folder of
  `tests/Radar.UnitTests`. Tests that need SQL Server use Testcontainers, not a developer database.
- Never log or return secrets, source `settings` values, tokens or full personal data.
