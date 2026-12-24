# ADR 0003: Límite de concurrencia global por fuente (D-10)

- **Estado:** Aceptada
- **Fecha:** 2026-12-05

## Contexto

`radar.sources.max_concurrency` limitaba las búsquedas por fuente solo dentro de cada proceso (un semáforo en el worker).
Con varias réplicas el límite real era `réplicas × máximo`, y se excedía la cuota del proveedor (ARCH-006). Los workers no
acceden a la base de datos por regla de arquitectura.

## Decisión

El límite es **global por fuente** y se aplica donde se libera el trabajo: el relay del outbox (API). Con
`Radar:Outbox:EnforceSourceConcurrency` activo (por defecto):

1. El relay no toma los mensajes de una fuente cuyas búsquedas `Running` ya alcanzan `max_concurrency`.
2. Si el lote trae búsquedas, toma `sp_getapplock 'radar.outbox.dispatch'` (exclusivo, a nivel de transacción, sin
   espera); si otra réplica lo tiene, omite la ronda.
3. Con el candado recuenta por fuente, libera hasta el cupo y deja el resto sin tocar. `radar.outbox.searches_deferred`
   cuenta lo diferido.

No se agrega infraestructura ni dependencias: usa la persistencia existente. El semáforo del worker se mantiene como
defensa en profundidad y cubre también al worker de Python.

## Consecuencias

- Con N réplicas de la API el límite se respeta (prueba con dos relays en `OutboxSourceConcurrencyTests`).
- La liberación se serializa entre instancias de la API mientras el control está activo.
- Una búsqueda atascada en `Running` retiene su cupo hasta que mantenimiento la expira (15 min).
- Cambiar `max_concurrency` se aplica a la siguiente búsqueda.
- Se desactiva con `EnforceSourceConcurrency = false`.