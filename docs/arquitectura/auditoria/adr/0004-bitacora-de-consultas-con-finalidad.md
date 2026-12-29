# ADR propuesto 0004: bitácora de consultas con finalidad

- **Estado:** Propuesto
- **Origen:** auditoría de arquitectura, hallazgo HAL-004

## Contexto

Cada búsqueda guarda quién la pidió (`requested_by`), cuándo (`requested_at`), su origen (`Manual`/`Automatic`) y sobre quién
(`ScreeningService.cs:111`). No guarda **para qué**. Ante el titular de los datos o la autoridad, EY debe poder demostrar la
finalidad legítima de cada consulta de antecedentes.

## Decisión

1. Campo `purpose` en la solicitud de búsqueda: código de un catálogo cerrado (p. ej. `onboarding-proveedor`,
   `due-diligence`, `monitoreo`, `investigacion-forense`) + `purposeReference` libre opcional (número de encargo).
2. Cambio de contrato **aditivo** (expand/contract): opcional en v1 con valor por defecto por aplicación; tras un periodo
   anunciado, obligatorio. Se actualizan los espejos TS y Python.
3. El monitoreo hereda la finalidad del alta del proveedor.
4. La bitácora (búsqueda + finalidad + actor) es de solo inserción y entra en la tabla de retención (ADR propuesto 0003).

## Alternativas consideradas

- **Finalidad por aplicación, no por consulta:** más simple, pero no distingue usos dentro de un mismo cliente.
- **Texto libre obligatorio:** no se puede analizar ni auditar.

## Consecuencias

- Integradores (iHub AI y otros) deben enviar el campo cuando pase a obligatorio.
- El informe PDF y la vista de búsqueda muestran la finalidad.
