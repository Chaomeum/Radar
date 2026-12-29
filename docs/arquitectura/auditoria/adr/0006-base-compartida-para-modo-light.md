# ADR propuesto 0006: base compartida para el modo light

- **Estado:** Propuesto
- **Origen:** auditoría de arquitectura, hallazgos HAL-010 y HAL-018
- **Requiere:** definición de producto del modo light y decisión legal sobre reutilización entre clientes (P-07)

## Contexto

El modo light debe consultar «una base compartida que se refresca periódicamente». Hoy la reutilización de resultados es por
cliente (ADR 0012) y la reutilización entre clientes está en pausa a la espera de Legal. El sujeto se identifica por
`SHA-256(tipo|país|documento|nombre normalizado)`; sin documento, dos homónimos son el mismo sujeto.

## Decisión

1. La **base compartida** contiene solo datos de fuentes públicas: resultado por fuente y sujeto, evidencia, fecha de captura.
   Nunca contiene quién buscó, finalidad, carteras ni disposiciones.
2. Se alimenta de dos formas: descargas completas de listas que lo permiten (sanciones, inhabilitados) y resultados en vivo
   de due diligence, si Legal permite compartirlos entre clientes.
3. Solo se comparten resultados de sujetos con **identificador fuerte** (documento válido); los demás no se reutilizan.
4. Light es un **plan** de `SearchPlanner` («solo vigentes de la base compartida»), no un flujo nuevo.
5. Separación garantizada por esquema (`radar_shared` sin columna de cliente) y regla ArchUnit: el módulo Ingesta no lee
   tablas de cliente.

## Alternativas consideradas

- **Base física separada (servicio de ingesta, opción B):** aislamiento por infraestructura; más operación. Se elige si Legal
  lo exige.
- **Seguir con reutilización por cliente:** no da el coste ni la velocidad que promete el modo light.

## Consecuencias

- Tablas nuevas y jobs de refresco por fuente; el estado «vigente» depende del TTL de cada fuente (ya existe en catálogo).
- Hay que mostrar al cliente la fecha de captura de cada resultado light.
