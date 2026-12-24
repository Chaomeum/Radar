# Observabilidad del pipeline asíncrono

Panel y alertas para detectar, antes de que lo note un usuario, que una búsqueda no avanza (ARCH-011). El flujo es
API → outbox → Kafka → worker (C# o Python) → Kafka → API; cada tramo tiene una señal.

## Señales

| Señal | Métrica (meter) | Qué indica | Umbral de alerta propuesto |
| --- | --- | --- | --- |
| Antigüedad del outbox | `radar.outbox.oldest_age` (s) y `radar.outbox.pending` (`ForensicHub.Radar.Pipeline`) | El relay no publica: Kafka caído, relay desactivado o mensaje apartado | `oldest_age` > 120 s durante 5 min (crítica > 600 s) |
| Mensajes apartados | `radar.outbox.parked.current` y contador `radar.outbox.parked` (`...Delivery`) | Mensajes que esperan un `replay` manual | `parked.current` > 0 durante 15 min |
| Búsquedas expiradas | contador `radar.searches.expired` (`...Pipeline`) | Un worker no respondió dentro de `SearchTimeoutMinutes` | incremento > 0 en 15 min; crítica si > 5 en 15 min |
| Retraso de cola y workers | `radar.searches.oldest_in_flight_age` (s) y `radar.searches.in_flight` (API); `radar_worker_consumer_lag` y `radar_worker_queue_wait_seconds` (worker Python) | La cola crece o los workers no dan abasto | `oldest_in_flight_age` > 50 % de `SearchTimeoutMinutes` durante 5 min; `consumer_lag` > 50 durante 10 min |
| Rechazos de mensajes | `radar.messages.rejected` (`...Messaging`) | Un productor con versión que no se lee | cualquier incremento |
| Webhooks fallidos | `radar.webhooks.failed` (`...Delivery`) | Un receptor no recibió su resultado | cualquier incremento en 15 min |

> Los umbrales son una propuesta inicial; Operaciones los confirma al crear las alertas (en la auditoría figuraban como
> pendientes). Se ajustan sin cambiar código.

Los gauges del API los calcula `PipelineMonitor` consultando la base de datos cada `Radar:Pipeline:SampleIntervalSeconds`
(30) y se exportan con el resto de meters `ForensicHub.*`. Con varias instancias del API todas reportan lo mismo:
alerta sobre el máximo.

## Panel sugerido

1. **Cola:** `radar.outbox.pending`, `radar.outbox.oldest_age`, `radar.outbox.parked.current`.
2. **En vuelo:** `radar.searches.in_flight`, `radar.searches.oldest_in_flight_age`.
3. **Resultados:** `radar.searches.expired` (tasa), `radar.messages.rejected`, `radar.webhooks.failed`.
4. **Worker Python:** `radar_worker_consumer_lag`, `radar_worker_queue_wait_seconds`,
   `radar_worker_searches_processed_total`, `radar_worker_searches_failed_total`, `radar_worker_dead_lettered_total`.

## Worker Python

Con `RADAR_PYTHON_HEALTH_PORT` > 0 el worker abre `GET /health/live`, `GET /health/ready` (503 si algún consumidor dejó
de sondear Kafka más de `RADAR_PYTHON_MAX_PROCESSING_SECONDS` + 120 s) y `GET /metrics` (texto Prometheus). Escucha en
`RADAR_PYTHON_HEALTH_HOST` (por defecto `127.0.0.1`; en un contenedor usa `0.0.0.0` y no lo publiques fuera de la red de
la plataforma). Está apagado por defecto.

## Trazas API → worker → API

El API guarda el `traceparent` en el outbox y lo envía como cabecera Kafka. El worker C# lo continúa. El worker Python
lee la cabecera `traceparent` de la solicitud, abre su tramo (mismo `trace-id`, `span-id` nuevo), lo escribe en el log
(`trace <trace-id>`) y lo envía en la cabecera del resultado, de modo que el API continúa la misma traza al ingerirlo.
Si la solicitud no trae un `traceparent` válido, el resultado tampoco lo lleva. El worker Python no exporta spans por
sí mismo (no usa el SDK de OpenTelemetry): el tramo se correlaciona por el `trace-id` en logs y en la cabecera.

## Cómo diagnosticar

- `oldest_age` crece y `pending` también: revisar Kafka y `Outbox:Enabled`; `GET /admin/outbox` muestra el último error.
- `in_flight` crece con el outbox vacío: los workers no consumen; revisar `consumer_lag` y `/health/ready` del Python.
- `searches.expired` sube: el worker murió o tardó más que el plazo; buscar el `trace-id` de la búsqueda en los logs.