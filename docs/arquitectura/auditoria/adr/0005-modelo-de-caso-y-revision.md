# ADR propuesto 0005: modelo de Caso y revisión del analista

- **Estado:** Propuesto
- **Origen:** auditoría de arquitectura, hallazgos HAL-009 y HAL-008

## Contexto

El modelo termina en hallazgos de fuentes (`findings`). No existe dónde registrar la conclusión del analista (falso
positivo, confirmado, mitigado), quién la tomó y con qué criterio. La due diligence, el monitoreo («ya revisado») y la defensa
de un informe lo necesitan. Además, los hallazgos no registran versión del productor, despliegue del modelo ni hash del
prompt.

## Decisión

1. Nuevo módulo **Casos y evidencia** con: `Case` (sujeto, cliente, finalidad, plan, estado, responsable), `CaseFinding`
   (referencia inmutable a un hallazgo) y `Disposition` (decisión, motivo, actor, fecha; solo inserción).
2. Un Caso se abre a partir de uno o varios screenings; el informe se emite desde el Caso.
3. Los hallazgos ganan `producer_version`, `model_deployment` y `prompt_sha256` (mensaje de resultado con `SchemaVersion` 2,
   compatible hacia atrás).
4. El monitoreo compara contra el último Caso cerrado y solo notifica hallazgos sin disposición.

## Alternativas consideradas

- **Columnas de revisión en `findings`:** mezcla dato de fuente (compartible) con conclusión del cliente (privada) y rompe la
  separación que exige el modo light.
- **Herramienta de casos externa:** duplica sujetos y evidencias fuera del perímetro de Radar.

## Consecuencias

- Nuevas tablas y endpoints `/api/v1/cases` (aditivos); pantallas nuevas en el portal.
- El nivel de riesgo «del cliente» pasa a ser el del Caso revisado, no el bruto del screening.
