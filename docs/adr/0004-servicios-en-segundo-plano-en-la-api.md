# ADR 0004: Servicios en segundo plano dentro de la API y varias instancias

- **Estado:** Aceptada
- **Fecha:** 2026-12-15

## Contexto

La API aloja servicios en segundo plano: el relay del outbox, el mantenimiento, el despachador de webhooks, el consumidor
de resultados y el muestreo del pipeline. El README decía que el relay y el mantenimiento suponían una sola instancia de
la API, pero no había una prueba que lo respaldara (ARCH-007, D-14). Tampoco había un interruptor para apagar el
consumidor de resultados (ARCH-008).

## Decisión

1. Los servicios siguen dentro de la API (un solo despliegue). Cada uno se puede apagar por configuración:

   | Servicio | Interruptor |
   | --- | --- |
   | Relay del outbox | `Radar:Outbox:Enabled` |
   | Mantenimiento | `Radar:Maintenance:Enabled` |
   | Despachador de webhooks | `Radar:Webhooks:Enabled` |
   | Consumidor de resultados | `Radar:Results:ConsumerEnabled` |
   | Muestreo del pipeline | `Radar:Pipeline:Enabled` |

   Todos están encendidos por defecto. Con ellos se puede separar un rol (por ejemplo, una instancia solo para webhooks).
2. **Se admiten varias instancias de la API.** La prueba `MultiInstanceTests` corre dos relays, dos mantenimientos y dos
   despachadores a la vez contra la misma base y verifica que no hay doble publicación, doble expiración ni doble entrega.
   La exclusión se apoya en la base: `UPDLOCK/READPAST` en el relay, el arrendamiento (*lease*) en el despachador, bloqueos
   de fila por screening y un mantenimiento idempotente. El límite global por fuente usa `sp_getapplock`
   ([ADR 0003](0003-limite-global-por-fuente.md)).

## Consecuencias

- La nota de una sola instancia se retira del README.
- Si se agrega otro servicio en segundo plano, debe tener su interruptor y una prueba con dos instancias.
- No se probó contra Kafka real con varias réplicas en QA; esa medición sigue pendiente.
