# ADR propuesto 0008: estructura documental

- **Estado:** Propuesto
- **Origen:** auditoría de arquitectura, hallazgos HAL-015, HAL-025 y HAL-029

## Contexto

`README.md` tiene 1 584 líneas que mezclan tutorial, guía, referencia y explicación y contiene afirmaciones desactualizadas
(sin portal, ocho fuentes, Testcontainers como trabajo futuro). El estado de las fuentes se repite en cinco documentos con
cifras distintas. No existe `docs/dominio/`.

## Decisión

1. Estructura de [06-documentacion.md §3](../06-documentacion.md#3-estructura-objetivo-mínima): README corto, `docs/producto`,
   `docs/arquitectura`, `docs/adr` (con índice propio), `docs/dominio`, `docs/guias`, `docs/referencia`, `docs/operacion`,
   `docs/historico`.
2. La cobertura de fuentes se **genera** desde el catálogo (migraciones o `GET /sources`) y no se escribe a mano.
3. `AGENTS.md` es un puntero a `.github/copilot-instructions.md`.
4. Las reglas de idioma no cambian (español para documentación).

## Alternativas consideradas

- **Sitio de documentación (DocFX, MkDocs):** útil más adelante; no resuelve la duplicación.
- **Dejar el README único:** sigue creciendo y contradiciéndose.

## Consecuencias

- Una serie de PR de solo documentación; enlaces internos a revisar.
- `copilot-instructions.md` debe apuntar a la nueva ubicación del manual.
