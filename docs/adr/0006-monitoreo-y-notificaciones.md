# ADR 0006: Monitoreo periódico de proveedores y notificaciones

- **Estado:** Aceptada
- **Fecha:** 2026-12-05

## Contexto

Cada cliente (tenant) carga su cartera de proveedores y puede escanearla en lote. Falta que Radar la revise solo, cada
cierto tiempo, y avise si algo cambió: un proveedor sin hallazgos que ahora los tiene, hallazgos que cambiaron
(nuevos, resueltos o más graves) o que todo sigue igual. La frecuencia la elige el cliente.

## Decisión

**Configuración por cliente** (`monitoring_settings`): activado, frecuencia (`Daily`, `Weekly`, `Biweekly`,
`Monthly`), hora, zona horaria IANA, día de la semana o del mes (en meses cortos se usa el último día),
`NotifyOnlyOnChanges`, `NextRunAt` y `LastRunAt`. El cálculo de la próxima corrida es una función pura
(`MonitoringSchedule`) probada con fines de mes y cambios de horario.

**Planificador** (`MonitoringScheduler`, `BackgroundService` con interruptor `Radar:Monitoring:Enabled`, como los demás
servicios del ADR 0004). Seguro con varias instancias: reclama los clientes vencidos en una transacción con
`UPDLOCK, READPAST` sobre su fila de configuración, y la corrida tiene un índice único `(tenant_id, window_key)` donde
la clave de ventana sale de cliente + ventana programada, así que un doble disparo no duplica. Los escaneos salen por
`SupplierScreeningService` (mismos topes, `Refresh=true`, por tandas). Las corridas que quedaron en `Starting` se
retoman o se marcan fallidas. La corrida manual (`POST /monitoring/runs`) usa `sp_getapplock`, enfriamiento
(`ManualRunCooldownMinutes`) y responde 409/429.

**Detección de cambios** (`FindingsDiff`): huella de hallazgos por fuente + clave, comparada con la búsqueda completada
anterior del proveedor (capturada al lanzar). Clasifica `Baseline`, `NewFindings`, `Changed`, `Unchanged` o `Failed` y
cuenta nuevos, resueltos y severidad que sube; se guarda una fila `supplier_changes` por proveedor. El cierre
(`MonitoringRunFinalizer`) bloquea la corrida y la cierra cuando todas las búsquedas son terminales o vence el tiempo
límite; luego notifica una vez.

**Notificaciones**: puerto `INotificationChannel` con dos adaptadores. En la aplicación (`notifications`, por cliente,
leída/no leída, `payload` JSON y enlace) solo recibe `monitoring.run.completed`. Los webhooks firmados existentes
reciben además `supplier.findings.changed` (hasta `MaxSupplierEventsPerRun` por corrida) con el reintento ya vigente;
`webhook_deliveries.screening_request_id` pasó a ser nulable (migración aditiva). Con `NotifyOnlyOnChanges` no se envía
nada si no hubo cambios ni fallos.

**API v1 aditiva** y **portal** («Monitoreo», «Notificaciones» y contador en el menú): ver README.

## Alternativas descartadas

- Cron libre: más flexible pero difícil de validar y de explicar al cliente; los presets cubren el pedido.
- Un servicio distinto por cliente o `Timer` en memoria: no es seguro con varias instancias.
- Calcular cambios al consultar: caro y sin historial estable; se persiste al cerrar la corrida.

## Consecuencias

- El estado leído de las notificaciones es compartido por cliente, no por usuario.
- El archivado también es compartido por cliente: archivar saca el aviso de la bandeja de todo el equipo y lo marca
  como leído.
- Diferido: correo (el puerto lo permite sin tocar el resto), exclusión por proveedor, programación tipo cron y lectura
  por usuario.
- El primer escaneo de un proveedor no tiene referencia y se marca `Baseline`, sin avisar como cambio.
