---
applyTo: "workers/python/**"
---

# Python worker

- Python ≥ 3.12. From `workers/python`: `pip install -e .[dev]`, then `pytest` (tests in `tests/`).
- It consumes the same Kafka messages as the .NET worker. Message shapes must match `src/Radar.Contracts`
  (audit API-013); when one side changes, change both and add a contract test.
- Fail fast on missing configuration; never fall back to development connection strings (audit SEC-016).
- Poison messages: bounded retries, then dead-letter or a reported failure; never loop forever (audit ARCH-004).
- No secrets in code or tests. Use environment variables.
