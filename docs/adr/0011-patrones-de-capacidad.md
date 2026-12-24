# ADR 0011: patrones para un día de carga alta (WP-29)

- **Estado:** Aceptada (pasos 1–4 en QA desde 2026-12-08; pasos 5 y 7 fusionados, apagados y sin medir; paso 6 pendiente, es operación)
- **Fecha:** 2026-12-07

## Contexto

La línea base en QA ([performance.md](../performance.md#línea-base-en-qa-2026-12-07)) mide la configuración actual: 3
particiones, 1 worker y el límite global por fuente ([ADR 0003](0003-limite-global-por-fuente.md)). Resultados:

- **Capacidad:** unas 110–150 fuentes por minuto, unas 5–6 búsquedas de persona por minuto.
- **Ráfaga:** con 120 búsquedas creadas en 10 s, el 34 % de las fuentes expiró. El plazo de 15 minutos se cuenta desde la
  creación, así que mide el largo de la cola y no si el worker respondió.
- **Cola sin prioridad ni reparto:** es FIFO estricta. Una búsqueda interactiva creada detrás de la ráfaga esperó 14,5
  minutos para hacer 10 s de trabajo.
- **Monitoreo:** una corrida lanza hasta 1 000 proveedores de una vez, unas 22 000 fuentes (2,5–3,3 h de trabajo). Con las
  reglas actuales, casi todo expiraría y bloquearía al resto de los clientes.
- **AM:** concentra el 72–95 % del trabajo HTTP y se degrada bajo carga (p95 36–45 s). Comparte partición con fuentes que
  tardan milisegundos.
- **Creación:** crear una búsqueda pasa de 0,5 s a 2–3 s de p95 con ráfagas. La API no tiene límite de ritmo; solo lo
  tiene nginx, por IP.

Restricciones: una sola VM, sin infraestructura nueva y sin dependencias nuevas si el framework ya lo resuelve. Los cambios
de contrato se hacen en dos pasos: primero se agrega lo nuevo y, después, se retira lo viejo.

## Decisión

Se adoptan siete patrones, en este orden. Cada uno se entrega en un PR pequeño, apagado por configuración hasta medirlo,
y se vuelve a medir la ráfaga de 120 después de cada paso.

| # | Patrón | Qué cambia | Problema que ataca | Contrato o migración |
| --- | --- | --- | --- | --- |
| 1 | **Plazo por etapa** (deadline desde el despacho) | El relay fija `ExpiresAt` al publicar (publicación + tiempo de ejecución). Mantenimiento expira `Running` por `StartedAt` y `Pending` con un plazo de cola aparte, más largo para el trabajo masivo. La traza (`SearchTrace`) muestra los dos plazos. El relay no publica un mensaje cuyo `ExpiresAt` ya pasó: lo marca expirado en el mismo paso. Opción `Radar:Maintenance:DeadlineFromDispatch`. | El 34 % de expiradas sin que fallara ninguna fuente, y los 682 mensajes vencidos que el relay publicó y el worker descartó. | No: `ExpiresAt` ya es opcional en el contrato. |
| 2 | **Cola con prioridad** (priority queue) con antiinanición | Dos clases: **interactiva** (búsqueda individual de la API o del portal) y **masiva** (lote de proveedores y monitoreo). El relay atiende primero la interactiva y reserva una fracción del cupo para la masiva, para que no se quede sin turno. | La espera de 14,5 min de la búsqueda interactiva. | Migración aditiva: `priority` en `outbox_messages` con índice `(priority, created_at)`. |
| 3 | **Reparto justo por cliente** (fair queuing, round-robin ponderado) | Dentro de cada clase, el relay intercala por cliente en vez de seguir `created_at` global (`ROW_NUMBER() OVER (PARTITION BY tenant …)`). | Que la corrida de un cliente bloquee a los demás. | Migración aditiva, si hace falta `tenant_id` en el outbox. |
| 4 | **Control de admisión y contrapresión** (admission control, leaky bucket) | El monitoreo registra todos los proveedores, pero libera los bloques de búsquedas a ritmo, cuando el cliente tiene pocas búsquedas abiertas. La API limita por cliente con el `RateLimiter` de ASP.NET Core (sin dependencias) y responde 429 con `Retry-After` y un `code` estable. | La corrida de 1 000 proveedores, la latencia de creación y el límite por IP de nginx. | Sí, aditivo: nueva respuesta 429 en OpenAPI y en los espejos TS y Python. Revisar `RunTimeoutMinutes` (120). |
| 5 | **Mamparo** (bulkhead) para fuentes lentas | Nuevo perfil de ejecución para AM y GOBPE, que usan el clasificador, con tópico y consumidores propios; el resto deja de esperar detrás de AM en la partición. | El bloqueo en la cabeza de la partición y el paralelismo efectivo de 1,8 de 3. | Sí: valor nuevo en `ExecutionProfile` y `Topics`, espejos y migración de catálogo (en dos pasos). |
| 6 | **Consumidores en competencia** (competing consumers) y escala horizontal | Más particiones (12–24) y una segunda réplica del worker, según la regla de escala. La concurrencia dentro del bucle requiere cambiar el paquete chasis. | El techo de 110–150 fuentes por minuto. | Sin código: configuración y operación, con `docker stats` antes y después. La VM de QA (2 vCPU, 7,9 GB, sin swap) es compartida con otras aplicaciones y con Kafka, así que la segunda réplica probablemente necesite otro host o más recursos. |
| 7 | **Limitador por proveedor, reintento con espera y disyuntor** (token bucket, backoff, circuit breaker) en AM | Un ritmo compartido por proveedor de noticias en el worker, reintento con espera ante 429 y disyuntor si el proveedor sigue limitando. Si una edición falla, el resultado de AM lo indica en vez de informar «0 coincidencias» sin más. Foundry está apagado en QA, así que no explica la degradación. | Los 429 de Google Noticias bajo carga, el p95 de AM de 36–45 s y los resultados incompletos que no se señalan. | No en el contrato: se puede marcar en `payload` o en `findings`. |

La edad del mensaje pendiente más antiguo del outbox ya se mide (`radar.outbox.oldest_age`, con alerta en
[observability.md](../observability.md)); en la línea base hay que leerla junto con `radar.searches.expired`, que
avisa cuando el daño ya ocurrió.

### Patrones de diseño en el código

La tabla anterior dice qué hace el sistema; esta dice cómo se escribe. El código ya usa **Transactional Outbox**
(`OutboxRelay`), **Strategy** para las fuentes (`ISourceScraper`) y **Competing Consumers** (worker sobre Kafka). Se
mantienen y se agregan estos patrones:

| Paso | Patrón de diseño | Dónde y cómo |
| --- | --- | --- |
| 1 | **Message Expiration** (EIP) | El relay filtra los mensajes vencidos en la consulta de `PublishInTransactionAsync` (`OutboxRelay.cs:95-117`) y los marca expirados en la misma transacción. El worker conserva su control (`SearchExecutor.cs:36-40`) como segunda barrera. |
| 2 y 3 | **Strategy** | Interfaz `IOutboxDispatchPolicy`, que decide qué lote publica el relay. `FifoDispatchPolicy` es el comportamiento actual (`ORDER BY created_at`, `OutboxRelay.cs:113`); `PriorityFairDispatchPolicy` aplica clase, antiinanición y reparto por cliente. La configuración elige la estrategia, así que el cambio sale apagado y se revierte sin desplegar. |
| 4, monitoreo | **Process Manager** (saga orquestada sin compensaciones) | La corrida de monitoreo (`MonitoringRunStarter.LaunchAsync`, `MonitoringRunStarter.cs:186`) pasa a ser una máquina de estados persistida: un paso periódico libera el siguiente bloque cuando el cliente tiene menos de N búsquedas abiertas, y cierra la corrida al terminar o vencer. |
| 4, API | **Throttling** con el pipeline de middleware (Chain of Responsibility) | `RateLimiter` de ASP.NET Core con partición por cliente; responde 429 con `Retry-After`. |
| 5 | **Content-Based Router** (EIP) | El relay ya enruta por perfil (`Topics.SearchRequested(profile)`); el mamparo solo agrega un perfil y su tópico. La API elige el perfil `Slow` al escribir el outbox (`SlowSourcesOptions.ProfileFor`), según `Radar:Outbox:SlowSources`. |
| 7 | **Decorator** sobre `HttpClient` (`DelegatingHandler`) | Un manejador por proveedor de noticias en el cliente con nombre ya registrado (`ServiceCollectionExtensions.cs:37`): `TokenBucketRateLimiter` de `System.Threading.RateLimiting` (incluido en `Microsoft.AspNetCore.App`, sin dependencias nuevas), reintento con espera ante 429 y disyuntor. |
| 7 | **Result / Notification** | Cada edición de AM devuelve su estado (`Ok`, `RateLimited`, `Failed`) en el `payload`, y el resultado se marca como parcial si falló alguna. |

**Nota sobre el paso 5 (2026-12-08).** El mamparo enruta por configuración y no por una migración del catálogo: AM y GOBPE
siguen con perfil `Http` en `radar.sources` (sin tocar la columna ni su restricción) y la API publica sus búsquedas en el
tópico `slow` solo con `Radar:Outbox:SlowSources:Enabled`. Así se apaga sin desplegar, y el único cambio de contrato es el
valor aditivo `Slow` en `ExecutionProfile` y `Topics`, con sus espejos; no hace falta la migración de catálogo en dos pasos.

Se descartan:

- **Saga con compensaciones.** No hay una transacción distribuida que deshacer: el outbox ya hace atómicos la escritura y
  la publicación, y repetir una búsqueda no tiene efectos secundarios.
- **CQRS o event sourcing.** La lectura no es el cuello de botella.
- **Un disyuntor escrito a mano.** Si `DelegatingHandler` con `System.Threading.RateLimiting` no basta, se evalúa
  `Microsoft.Extensions.Http.Resilience`, que sería una dependencia nueva.

### Contraste con catálogos de la industria

Se revisaron los hallazgos de la línea base contra el catálogo de
[patrones de nube de Azure](https://learn.microsoft.com/en-us/azure/architecture/patterns/), sus
[antipatrones](https://learn.microsoft.com/en-us/azure/architecture/antipatterns/) y el pilar de
[eficiencia del rendimiento](https://learn.microsoft.com/en-us/azure/well-architected/performance-efficiency/), contra
la [Builders' Library de AWS](https://aws.amazon.com/builders-library/) y contra el
[libro SRE de Google](https://sre.google/sre-book/table-of-contents/). Resultado: los siete pasos coinciden con el
catálogo, y salen cuatro ajustes y dos verificaciones.

| Hallazgo | Patrón o práctica de referencia | Estado en el ADR |
| --- | --- | --- |
| Cola larga que el worker descarta tarde (34 % expiradas, 682 vencidos publicados) | [Queue-Based Load Leveling](https://learn.microsoft.com/en-us/azure/architecture/patterns/queue-based-load-leveling) y *load shedding* ([AWS](https://aws.amazon.com/builders-library/using-load-shedding-to-avoid-overload/), [Google: Handling Overload](https://sre.google/sre-book/handling-overload/)): descartar pronto lo que ya no sirve. | Cubierto: Kafka y outbox nivelan la carga; el paso 1 descarta en el relay. **Ajuste:** descartar también en el paso 4 cuando el cliente supera su cupo, y no solo al expirar. |
| Interactiva esperó 868 s | [Priority Queue](https://learn.microsoft.com/en-us/azure/architecture/patterns/priority-queue) | Cubierto (paso 2). |
| Un cliente bloquea a los demás | [Antipatrón Noisy Neighbor](https://learn.microsoft.com/en-us/azure/architecture/antipatterns/noisy-neighbor/noisy-neighbor) y [equidad en sistemas multiinquilino (AWS)](https://aws.amazon.com/builders-library/fairness-in-multi-tenant-systems/) | Cubierto (pasos 3 y 4). **Ajuste:** el cupo por cliente debe ser parte de la decisión pendiente, con el límite en el borde y no solo en el relay. |
| AM bloquea fuentes rápidas en la misma partición | [Bulkhead](https://learn.microsoft.com/en-us/azure/architecture/patterns/bulkhead) y [Sequential Convoy](https://learn.microsoft.com/en-us/azure/architecture/patterns/sequential-convoy) (bloqueo en la cabeza de la partición) | Cubierto (paso 5). |
| 429 de Google Noticias | [Rate Limiting](https://learn.microsoft.com/en-us/azure/architecture/patterns/rate-limiting-pattern), [Retry](https://learn.microsoft.com/en-us/azure/architecture/patterns/retry) con [espera y *jitter* (AWS)](https://aws.amazon.com/builders-library/timeouts-retries-and-backoff-with-jitter/) y *adaptive throttling* ([Google: Handling Overload](https://sre.google/sre-book/handling-overload/)) | Parcial. **Ajuste:** la espera del paso 7 lleva *jitter* y respeta `Retry-After`; el límite se reduce al ver 429 y no solo se fija. |
| Reintentos que multiplican carga | [Antipatrón Retry Storm](https://learn.microsoft.com/en-us/azure/architecture/antipatterns/retry-storm/) y [fallos en cascada (Google)](https://sre.google/sre-book/addressing-cascading-failures/) | Revisado: solo reintenta el worker (2 intentos) y Kafka si el worker cae; el relay y el mantenimiento no vuelven a encolar. Ver la tabla de antipatrones. |
| 502 durante el despliegue de #139 | [Health Endpoint Monitoring](https://learn.microsoft.com/en-us/azure/architecture/patterns/health-endpoint-monitoring) (preparación antes de recibir tráfico) | Fuera de WP-29: es el pendiente «despliegue sin corte». |
| El relay puede publicar y el mantenimiento expirar a la vez | [Idempotent Consumer](https://learn.microsoft.com/en-us/azure/architecture/patterns/idempotent-consumer) | **Verificación:** confirmar que el worker ignora un mensaje de una fuente ya cerrada; el paso 1 debe tener un test de esa carrera. |
| Consulta del relay con el outbox lleno | [Index Table](https://learn.microsoft.com/en-us/azure/architecture/patterns/index-table) | Cubierto: índice `(priority, created_at)` del paso 2. |

Patrones revisados y sin evidencia de necesidad hoy: [Cache-Aside](https://learn.microsoft.com/en-us/azure/architecture/patterns/cache-aside)
(las fuentes son consultas únicas por persona; no hay lecturas repetidas medidas),
[Claim Check](https://learn.microsoft.com/en-us/azure/architecture/patterns/claim-check) (la evidencia va a Blob; no se midió el
tamaño de los mensajes de Kafka), [Materialized View](https://learn.microsoft.com/en-us/azure/architecture/patterns/materialized-view)
y CQRS (la lectura no es el cuello), [Sharding](https://learn.microsoft.com/en-us/azure/architecture/patterns/sharding),
[Geode](https://learn.microsoft.com/en-us/azure/architecture/patterns/geodes) y
[Deployment Stamps](https://learn.microsoft.com/en-us/azure/architecture/patterns/deployment-stamp) (una sola VM, sin
problema de datos ni de región). Se reevalúan si una medición lo justifica.

### Antipatrones en el código

Revisión del código de `main` (d7423f6) contra el
[catálogo de antipatrones de Azure](https://learn.microsoft.com/en-us/azure/architecture/antipatterns/). «Confirmado» quiere
decir que la línea base lo midió; «probable», que el código lo muestra pero falta medirlo.

| Antipatrón | Estado | Evidencia | Qué lo resuelve |
| --- | --- | --- | --- |
| [Noisy Neighbor](https://learn.microsoft.com/en-us/azure/architecture/antipatterns/noisy-neighbor/noisy-neighbor) | Confirmado | Cola FIFO global (`OutboxRelay.cs:113`); la interactiva esperó 868 s detrás de la ráfaga. | Pasos 2, 3 y 4. |
| [Busy Front End](https://learn.microsoft.com/en-us/azure/architecture/antipatterns/busy-front-end/) | Confirmado en el código | «Ejecutar ahora» crea hasta 1 000 búsquedas dentro de la petición HTTP (`MonitoringService.cs:36` → `MonitoringRunStarter.LaunchAsync`, bloques en serie en `:267-270`). Compite con la API y, si el cliente corta la conexión, la corrida queda a medias. | Paso 4 (Process Manager): la petición solo reclama la corrida y responde; el lanzamiento va en segundo plano ([Asynchronous Request-Reply](https://learn.microsoft.com/en-us/azure/architecture/patterns/asynchronous-request-reply)). Ya disponible tras `Radar:Monitoring:LaunchInBackground` (apagado por defecto). |
| [Retry Storm](https://learn.microsoft.com/en-us/azure/architecture/antipatterns/retry-storm/) | Leve | El 429 es reintentable (`SourceHttp.cs:154`) y el worker espera 5 s × intento, sin *jitter* ni `Retry-After` (`SearchExecutor.cs:59`). AM repite todo el abanico de ediciones si fallan todas (`AdverseMediaScraper.cs:85-88`). Multiplica por 2 como máximo, pero sincroniza los reintentos contra un proveedor que ya limita. | Paso 7: *jitter*, `Retry-After` y que el 429 de AM pase por el limitador y no por el reintento del worker. |
| [Chatty I/O](https://learn.microsoft.com/en-us/azure/architecture/antipatterns/chatty-io/) | Probable | AM lanza a la vez todas las consultas proveedor × edición × consulta (`AdverseMediaScraper.cs:83-84`), sin ritmo por proveedor: es el origen de los 429. El relay espera cada `ProduceAsync` en serie con `acks=all` (`OutboxRelay.cs:142-164`). | AM: paso 7. Relay: medir; si pesa, publicar el lote sin esperar uno a uno y confirmar al final. |
| [Busy Database](https://learn.microsoft.com/en-us/azure/architecture/antipatterns/busy-database/) | Probable | La lectura del relay cuenta, por cada fila candidata, las búsquedas `Running` de su fuente (`OutboxRelay.cs:108-112`) y no hay índice por `(source_id, status)` en `source_searches` (solo `ix_source_searches_open` por `created_at`). Con 22 000 pendientes se ejecuta en cada sondeo y con `UPDLOCK`. | Medir con el outbox lleno (`OutboxSourceConcurrencyTests`); índice filtrado `(source_id) WHERE status = 'Running'` en la migración del paso 2. |
| [No Caching](https://learn.microsoft.com/en-us/azure/architecture/antipatterns/no-caching/) y [Extraneous Fetching](https://learn.microsoft.com/en-us/azure/architecture/antipatterns/extraneous-fetching/) | Probable, menor | Cada creación lee la taxonomía completa con sus términos (`ScreeningService.cs:75-76`, `:243`) y la copia en cada mensaje de AM y GOBPE. Con 1 000 proveedores son 2 000 copias en el outbox y en Kafka. | Medir tamaño del mensaje. Si pesa: caché en memoria de la taxonomía con invalidación al editarla, o enviar solo su versión ([Claim Check](https://learn.microsoft.com/en-us/azure/architecture/patterns/claim-check)), que cambia el contrato. |
| [Synchronous I/O](https://learn.microsoft.com/en-us/azure/architecture/antipatterns/synchronous-io/) | No encontrado | Sin `.Result`, `.Wait()` ni `GetResult()` sobre E/S. El único `ReadToEnd` lee un recurso incrustado. | — |
| [Improper Instantiation](https://learn.microsoft.com/en-us/azure/architecture/antipatterns/improper-instantiation/) | No encontrado | `IHttpClientFactory`, productor de Kafka y clientes de Blob se crean una vez; el navegador se comparte. | — |
| [Monolithic Persistence](https://learn.microsoft.com/en-us/azure/architecture/antipatterns/monolithic-persistence/) | Sin evidencia | Outbox, resultados y lecturas comparten SQL Server, pero no hay medición de contención entre ellos. | Reevaluar con Query Store tras los pasos 1–3. |

## Alternativas descartadas

- **Solo subir `SearchTimeoutMinutes`.** Oculta la cola: la búsqueda interactiva seguiría esperando detrás del monitoreo.
- **Otro broker o una cola con prioridad nativa** (Redis, RabbitMQ). Es infraestructura nueva en una sola VM. El outbox ya
  decide qué se publica y cuándo, así que la prioridad y el reparto caben allí.
- **Autoescalado.** No aplica a una VM única; se reevalúa si Radar pasa a un orquestador.
- **Una cola por cliente en Kafka.** Multiplica tópicos y particiones sin resolver la prioridad entre clases.

## Consecuencias

- Expirar vuelve a significar que el worker no respondió, y no que la cola estaba larga.
- El relay hace una consulta más compleja; hay que medirla con el outbox lleno (`OutboxSourceConcurrencyTests` sirve de
  base).
- La corrida de monitoreo puede durar más, pero termina sin expiraciones masivas y sin frenar a los usuarios
  interactivos.
- Los pasos 4 y 5 cambian contratos públicos: se agrega lo nuevo y los consumidores migran antes de retirar nada.

## Decisiones tomadas (2026-12-07)

Las tomó el equipo que administra Radar y reemplazan a D-4. Son valores iniciales: se revisan con la ráfaga de 120 en
QA después del paso 4.

- **Clases.** Interactiva: una búsqueda creada directamente (`POST /api/v1/screenings` o el portal). Masiva: todo lo que
  pasa por el lote de proveedores, sea lanzado a mano o por una corrida de monitoreo.
- **Objetivos por clase:**
  - interactiva: p95 < 2 min de principio a fin, aunque haya una corrida de monitoreo en curso;
  - masiva: sin expiraciones, y una corrida de 1 000 proveedores en menos de 4 h;
  - creación: p95 < 500 ms, medido dentro de la red.
- **Cupos por cliente:**
  - como máximo 10 búsquedas masivas abiertas a la vez por cliente; el monitoreo libera el siguiente bloque cuando baja
    de ese número;
  - 60 creaciones por minuto por cliente en la API; por encima, 429 con `Retry-After`.
- **Antiinanición:** la clase masiva conserva el 20 % de cada lote del relay mientras tenga mensajes esperando.

Todos los valores son configurables y cada paso sale apagado hasta medirlo.

## Cómo quedó el paso 7 (2026-12-08)

Se entregó en #152 (resultado parcial) y #153 (ritmo y pausa, opción `Radar:Sources:NewsThrottling`, apagada). Se aparta
del plan en tres puntos:

- **Disyuntor.** Es un contador de respuestas 429 o 503 seguidas por host, dentro del mismo `DelegatingHandler`
  (`NewsProviderGate`), y no `Microsoft.Extensions.Http.Resilience`. Basta para abrir y cerrar por tiempo sin una
  dependencia nueva y está cubierto por pruebas. Si hace falta estado semiabierto con sondeo o políticas por ruta, se
  evalúa ese paquete, como dice «Se descartan».
- **Sin reintento en el handler.** Reintentar dentro de AM multiplicaría las peticiones justo cuando el proveedor limita
  (Retry Storm). El reintento queda en el worker (#143), que respeta `Retry-After` cuando fallan todas las consultas.
- **503 cuenta como límite.** En QA, Google respondió 503 en 212 de las 226 consultas rechazadas; tratar solo el 429 no
  habría abierto la pausa.

El estado por edición es el `errorCode` de las ediciones que no devolvieron nada (sin él, la edición respondió) más
`isPartial` en el `payload`. El ritmo es por proceso del worker: con N réplicas, el ritmo efectivo es N veces el
configurado.