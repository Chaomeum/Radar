# Glossary and language policy

Single vocabulary for code, API contract and docs (audit CODE-006). Terms are English. The v1 contract is **not**
renamed to match it (decision D-7): where a v1 name differs, the glossary lists it under *Contract name*.

## Terms

| Term | Meaning | Contract name | Banned synonyms |
| --- | --- | --- | --- |
| application | A consumer system registered in Radar (has its own API key and settings). | `application` | project, app, client system |
| tenant | A customer of an application whose data is isolated from other tenants. | `clientId` | client, customer, account |
| screening | One request to check a subject against a set of sources; has a status and a risk level. | `screening` | check, case, request, query |
| subject | The person or company being screened. | `subject` | target, entity, party |
| source | An external site or list that Radar consults (SUNAT, OFAC, ...). Identified by its stable code. | `source` | provider, site, scraper (only for the implementing class) |
| search | The work done against one source for one screening. | `search` | query, lookup, job |
| finding | A match or note found by a search. | `finding` | hit, result item, alert |
| consumer | The system or person that calls the API. | n/a | user (for systems), caller |
| webhook | An outbound HTTP notification Radar sends when a screening changes state. | `webhook` | callback, hook |

## Language policy

- Identifiers, XML docs, comments, log messages and problem details (`detail`, `errorMessage`) are **English**.
- Every contract error carries a stable `code`; consumers localise by `code`, never by the text (decision D-6). The
  portal maps `code` to Spanish in `web/src/app/core/api/radar-api.ts` and `search-text.ts`.
- Spanish is allowed only in:
  1. literal strings that must match Spanish third-party web content (scrapers, parsers, country lists, keyword
     taxonomies), listed with a reason in `tests/Radar.ArchitectureTests/Architecture/SpanishLiteralsAllowed.txt`;
  2. user-facing text in `web/` (the portal is Spanish);
  3. `README.md` and `docs/` prose, and seed data in already-applied DbUp migrations (data, not code, such as source
     descriptions; translating it would need a new migration).
- `Radar.ArchitectureTests` enforces it (`LanguageTests`): no Spanish in identifiers, comments or XML docs, in log
  messages, in contract goldens or in string literals outside the allow-list. The allow-list may only shrink.