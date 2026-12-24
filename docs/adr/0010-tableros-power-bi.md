# ADR 0010: tableros de Power BI embebidos en el portal y datos para medir el monitoreo

- **Estado:** Propuesta
- **Fecha:** 2026-12-06

## Contexto

Se pidieron dos tableros de Power BI:

1. **Terceros y coincidencias:** distribución por nivel de riesgo, país y sector; coincidencias por fuente o lista; terceros con
   mayor riesgo; evolución del riesgo en el tiempo.
2. **Uso de búsquedas y periodicidad:** búsquedas por periodo, usuario y tipo (manual o automática); cumplimiento de la frecuencia
   de monitoreo; terceros sin búsqueda reciente.

El ADR 0008 dejó Power BI fuera de alcance. Hoy el portal tiene un inicio básico (`GET /dashboard`) y no hay nada de Power BI.
Los «terceros» son la cartera de cada cliente (`radar.suppliers`), no los clientes de EY.

Al revisar el código para estas métricas aparecen huecos que impiden medir bien el cumplimiento del monitoreo:

- Editar una programación la sobrescribe y borrarla la elimina físicamente; la corrida solo guarda el nombre y una etiqueta
  legible del alcance (`MonitoringScheduleService`, `monitoring_runs.schedule_name`, `scope_label`).
- Si el planificador se atrasa, `MonitoringSchedule.NextAfterRun` salta a la siguiente ventana futura y no queda registro de las
  ventanas que no se ejecutaron.
- Los terceros que una corrida programada omite porque otra los revisó hace poco (`DedupeWindowMinutes`) no dejan rastro en esa
  corrida.
- Una corrida revisa como máximo `MaxSuppliersPerRun` terceros; el resto queda fuera sin registro.
- El riesgo no se guarda por búsqueda: `suppliers.last_risk_level` se sobrescribe y solo hay historial en `supplier_changes` para
  las corridas de monitoreo.

## Decisiones

1. **Audiencia: embebido para los clientes en el portal** (Power BI Embedded, modelo *embed for your customers* o *app owns
   data*). El usuario `Client` ve solo su cliente y el personal de EY ve los clientes que administra, con seguridad por fila por
   `tenant_id` aplicada en el token de incrustación. Los usuarios no necesitan licencia de Power BI; se necesita una capacidad.
   Se puede validar antes internamente (personal de EY con licencia Pro) **sobre el mismo modelo**, para no rehacerlo.
2. **Contrato de lectura propio.** Power BI no lee las tablas de `radar` (criterio de compatibilidad: ningún consumidor accede a
   la base). Se crea el esquema `reporting` con vistas versionadas (`reporting.v1_*`), tratado como contrato público: los cambios
   incompatibles crean `v2_*` y la versión anterior se mantiene. Modelo en estrella: hechos (búsquedas, corridas, cobertura por
   tercero, ventanas de monitoreo) y dimensiones (cliente, tercero, fuente, fecha). Toda vista lleva `tenant_id`.
3. **Minimización de datos.** Las vistas `v1` no exponen datos de personas naturales (nombre ni documento cuando el tercero es
   `Person`) mientras no exista una política de datos personales para Power BI (WP-31). Las personas jurídicas se muestran con su
   razón social.
4. **Datos para medir el cumplimiento** (migraciones aditivas, sin cambios de contrato de la API v1):
   1. **Configuración aplicada a cada corrida:** `monitoring_runs` guarda una copia de la frecuencia y del filtro de alcance
      (`scope_filter` JSON) al reclamar la corrida. Las programaciones pasan a borrado lógico (`deleted_at`): dejan de verse y de
      ejecutarse, pero conservan su fila y el vínculo con sus corridas. El nombre único por cliente se aplica solo a las no
      borradas.
   2. **Registro de ventanas esperadas:** tabla `monitoring_windows` con una fila por ventana vencida de cada programación activa:
      cuándo tocaba, la frecuencia vigente, la corrida que la atendió (o ninguna) y su estado (`Executed` o `Missed`). Las
      ventanas que el planificador salta quedan como `Missed`. El retraso es `started_at - due_at` de la corrida.
   3. **Cobertura de terceros:** tabla `monitoring_run_exclusions` con los terceros del alcance que una corrida no busca, y por
      qué: `Covered` (revisado por otra corrida dentro de `DedupeWindowMinutes`; guarda esa corrida) o `OverLimit` (fuera de
      `MaxSuppliersPerRun`). Es una tabla aparte para no cambiar `supplier_changes`, `suppliersTotal`, los correos ni los
      webhooks.
   4. **Búsquedas manuales:** no requieren cambios. El origen (`Automatic` o `Manual`) ya está en `screening_requests.origin`;
      el reporte mide ambos y negocio elige cuál cuenta para el cumplimiento.
5. **Indicadores:**
   - *Terceros sin búsqueda reciente:* terceros activos cuya última búsqueda terminada es más antigua que un umbral, o que nunca
     se buscaron.
   - *Cumplimiento de la frecuencia:* para el cliente, porcentaje de terceros del alcance revisados con éxito dentro de su
     periodo; para EY, ventanas ejecutadas sobre esperadas, retraso y fallos por fuente.
   Los umbrales son parámetros del reporte, no constantes del código.

## Fuera de alcance por ahora (bloqueado)

| Tema | Depende de |
| --- | --- |
| Modelo semántico, actualización e incrustación en el portal | Capacidad de Power BI, *gateway* hacia la base privada (o exportación a almacenamiento) y autorización de TI para enviar datos de clientes al servicio Power BI |
| Datos de personas naturales en los tableros | Política de datos personales (WP-31) |
| Evolución del riesgo | Definir el alcance (por tercero o de la cartera); requiere guardar el riesgo por búsqueda |
| Umbral de «reciente» y si las búsquedas manuales cuentan | Definición de negocio (no bloquea las vistas: son parámetros) |

## Alternativas descartadas

- **Conectar Power BI a las tablas de `radar`:** acopla el reporte al modelo interno y rompe el criterio de compatibilidad.
- **Consultas en vivo (DirectQuery) contra la base transaccional:** compite con las búsquedas en una base compartida; se prefiere
  importación con actualización programada.
- **Agregar valores a `supplier_changes.change_kind`:** cambia un contrato público (`/monitoring/runs/{id}/changes`, webhooks) y
  los totales de las corridas.
- **Historial completo de versiones de las programaciones:** la copia en cada corrida más el registro de ventanas responden lo que
  piden los tableros con menos piezas.

## Consecuencias

- Las vistas `reporting.v1_*` son contrato: cambiarlas exige compatibilidad o una versión nueva.
- Las programaciones borradas siguen en la base; el portal y la API no las muestran.
- El cumplimiento solo se puede medir desde que existen estas tablas; no se reconstruye el pasado.
- La capacidad de Power BI Embedded es un costo mensual fijo, independiente del número de usuarios.

## Referencias

- Microsoft Learn, [Power BI embedded analytics overview](https://learn.microsoft.com/power-bi/developer/embedded/embedded-analytics-power-bi).
- Microsoft Learn, [Multitenancy with service principal profiles](https://learn.microsoft.com/power-bi/developer/embedded/embed-multi-tenancy).
- ADR 0001 (aislamiento por cliente), ADR 0006 (monitoreo), ADR 0008 (inventario de terceros).
