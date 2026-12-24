# Rendimiento y capacidad (WP-29)

Plan de medición, umbrales, reglas de escala y la primera línea base en QA (ver «Línea base en QA»). Los patrones
elegidos a partir de esa medición están en [ADR 0011](adr/0011-patrones-de-capacidad.md).

> **Solo local / solo QA.** Ninguna prueba de carga corre contra producción. En QA la autoriza el equipo que administra
> las VM (Identidad y entrega), con sujetos ficticios y un cliente de prueba propio (PERF-015).
> `tests/perf/Run-LocalLoad.ps1` se niega a apuntar a un host que no sea localhost.

## Objetivos provisionales (D-4)

| Métrica | Objetivo |
| --- | --- |
| Búsquedas concurrentes | 20 |
| API, crear y leer una búsqueda | p95 < 500 ms |

Siguen provisionales: la línea base de QA muestra que «20 búsquedas concurrentes» no basta como objetivo, porque el
problema aparece con ráfagas mayores y con el monitoreo (ver «Línea base en QA»). El ADR 0011 propone objetivos por tipo
de trabajo.

## Harness local

1. `.\scripts\radar.ps1 Start` (compose local).
2. `.\tests\perf\Run-LocalLoad.ps1 -Concurrency 20 -Requests 200` crea búsquedas con sujetos ficticios, las lee y muestra
   p50/p95/máximo por operación. Sale con código 1 si algún p95 supera el objetivo.
3. `dotnet test tests\Radar.UnitTests --filter SanctionsScanBaseline --logger "console;verbosity=detailed"` mide el escaneo
   de una lista sintética de 100 000 entradas (el tamaño de las listas grandes) y su memoria residente.

Medición local (compilación Debug, máquina compartida, lista sintética de 100 000 entradas, 40 búsquedas):

| Medida | Antes | Después del índice |
| --- | --- | --- |
| Escaneo p50 | ~1040 ms | ~720 ms |
| Escaneo p95 | ~2040 ms | ~1410 ms |
| Memoria de la lista | ~161 MB | ~165 MB (incluye el índice) |

El corpus sintético reparte pocos prefijos distintos, así que es un peor caso: en listas reales hay más prefijos y el
índice descarta más candidatos. La prueba de regresión acota p95 en 5000 ms (Debug, para no ser inestable en CI).

## Cambios de código

| Hallazgo | Estado |
| --- | --- |
| PERF-004 (tope de memoria al descargar listas) | Ya existía: `SourceHttp` corta en 100 MiB con `SourceUnavailable` (`SourceHttpTests`). Se midió la memoria de la lista. |
| PERF-005 (escaneo lineal) | `SanctionsList` indexa por prefijo de 3 letras del token clave y por documento; el escáner solo puntúa los candidatos. Mismo criterio que `NameSimilarity.MayMatch`, mismas coincidencias y mismo orden. |
| PERF-003 (consumo secuencial) | Particiones configurables (`Radar:Outbox:TopicPartitions`, `Radar:Worker:Partitions`) y consumidores acotados por ellas. La concurrencia dentro del bucle exige cambiar el paquete chasis `KafkaConsumerLoop`: queda como seguimiento. |
| ARCH-006 / D-10 (límite por fuente) | Global, aplicado en el relay del outbox. Ver [ADR 0003](adr/0003-limite-global-por-fuente.md). |
| PERF-016 (límite cacheado) | `SearchExecutor` reemplaza el semáforo cuando cambia `MaxConcurrency` del catálogo, sin reiniciar. |
| PERF-009 (relay serial) | Pertenece a WP-22. |

## Regla de escala

Las particiones solo se fijan al crear el tópico. Debe cumplirse `particiones >= réplicas × consumidores por bucle`;
`Radar:Worker:Partitions` debe reflejar las particiones reales del tópico existente. Con 3 particiones y `Http` = 3 se
saturan 3 búsquedas HTTP en paralelo por grupo de consumo; para 20 búsquedas concurrentes súbase a 12–24 particiones y
repártanse entre réplicas.

## Plan de línea base en QA (B0–B6)

Solo en QA, con sujetos ficticios, un cliente de prueba propio y fuentes simuladas o con cuota acordada.

| Paso | Escenario | Umbral |
| --- | --- | --- |
| B0 | Reposo: CPU, RSS y latencia de la API sin carga | Referencia |
| B1 | 1 búsqueda completa, todas las fuentes | Registrar duración por fuente |
| B2 | 20 búsquedas concurrentes (D-4) | API p95 < 500 ms; sin `DeadLettered` |
| B3 | Lista grande (100 000 entradas) bajo B2 | RSS del worker estable; escaneo p95 < 1 s en Release |
| B4 | Medios adversos (AM) bajo B2 | p95 y RSS de AM; tiempo de Foundry dentro del presupuesto de 270 s (PERF-014) |
| B5 | Dos réplicas del worker | Nunca más de `max_concurrency` en `Running` por fuente |
| B6 | Remojo de 4 h a 50 % de B2 | Sin fuga de memoria ni crecimiento de lag |

## Línea base en QA (2026-12-07)

**Método.** Cliente de prueba `perf-baseline`, con las mismas 64 fuentes que el cliente de demostración. Las búsquedas se
crearon con `POST /api/v1/screenings` desde la sesión del portal (navegador → nginx → API). Los tiempos salen del detalle
de cada búsqueda (`createdAt`, `startedAt`, `completedAt` y `durationMs` por fuente). Sujetos ficticios: dos de cada tres
son personas y uno es empresa, con un RUC de dígito verificador válido. La configuración era la de siempre: 3 particiones,
1 worker, 3 bucles HTTP y 1 bucle de navegador, el límite global por fuente (ADR 0003) y la expiración a los 15 minutos.

Definiciones:
- **Espera en el outbox:** `startedAt − createdAt`. El relay marca `Running` al publicar en Kafka.
- **Espera en Kafka:** `completedAt − startedAt − durationMs`. Es el tiempo que el mensaje espera en la partición.
- **Trabajo:** suma de `durationMs`.

| Escenario | Búsquedas (fuentes) | Crear: latencia | Fin a fin | Espera en el outbox p50 / p95 | Espera en Kafka p50 / p95 | Rendimiento | Expiradas |
| --- | --- | --- | --- | --- | --- | --- | --- |
| B1: una búsqueda, histórico | 1 (22–27) | ~0,4–0,5 s | 22–55 s | — | — | — | 0 |
| 5 concurrentes, más 7 sondas | 12 | ~2 s | final a los 291 s | 20 s / 242 s | 24 s / 154 s | 51 fuentes/min | 0 |
| B2: 20 concurrentes (D-4) | 20 | 0,8–1,8 s | p50 190 s, p95 227 s | 102 s / 200 s | 16 s / 75 s | 108 fuentes/min | 0 |
| Ráfaga: 120 en 6 olas de 20 (~10 s) | 120 (2 840) | p50 1,0 s, p95 3,2 s | p50 919 s, p95 926 s | 556 s / 924 s | 1 s / 85 s | ~113 fuentes/min | **961 (34 %)** |

Hallazgos:

1. **La capacidad sostenida es de unas 110–150 fuentes por minuto.** Equivale a unas 5–6 búsquedas de persona por minuto
   (≈ 22 fuentes cada una), o unas 300 por hora. La ráfaga de 120 búsquedas (≈ 25 minutos de trabajo) superó el plazo de
   15 minutos.
2. **El plazo se cuenta desde la creación** (`MaintenanceService.cs:63`; `ExpiresAt` en `ScreeningService.cs:290`). Cuando
   la cola supera los 15 minutos, todo lo que queda atrás expira, sin importar la fuente: WBDEBARRED 76, ONUNC 72,
   IAVIAJES 61, …, AM 32. 102 de las 120 búsquedas terminaron `CompletedWithErrors`. Además, el relay publica mensajes
   ya vencidos. El primer barrido de mantenimiento (máximo 500 por ronda, cada 30 s) liberó cupos, y el relay publicó
   682 búsquedas cuyo `ExpiresAt` ya había pasado. El worker las rechazó todas entre las 23:57:12 y las 23:57:16
   («reached the worker after its deadline», `SearchExecutor.cs:36-40`). No se ejecutó nada de más, pero cada rechazo es
   un viaje por Kafka. En las búsquedas completadas, la espera en Kafka no pasó de 153 s: la cola estaba en el outbox y
   el límite por fuente funcionó.
3. **No hay prioridad ni reparto justo.** El relay publica en orden estricto de `created_at` (`OutboxRelay.cs:113`). Una
   búsqueda de prueba creada ~60 s después de la ráfaga tardó **868 s (14,5 min)**: 865 s esperó en el outbox y solo
   ~10 s fueron trabajo. Terminó a 32 s de expirar. Es lo que vería un usuario interactivo durante una corrida de
   monitoreo.
4. **El monitoreo encola todo de una vez.** `MonitoringRunStarter.cs:267-270` lanza todos los proveedores del alcance en
   bloques de 200 (`MaxSuppliersPerRun` = 1 000). Una corrida de 1 000 proveedores son unas 22 000 fuentes, entre 2,5 y
   3,3 horas de trabajo a este ritmo. Casi todo expiraría y bloquearía a los demás clientes durante 15 minutos por ola.
5. **AM domina el trabajo:** 72–95 % del tiempo HTTP. Sola tarda 12–18 s; bajo carga, p50 20–31 s y p95 36–45 s. Foundry
   no interviene: no aparece en los registros, porque el clasificador está apagado. Google Noticias respondió **429** bajo
   carga, hasta 45 líneas con «429» en el registro del worker. AM no reintenta esa edición y termina con lo que trajo
   Bing (`AdverseMediaScraper.cs:83-88`). El resultado puede quedar incompleto sin que el usuario lo vea; hay que
   verificarlo.
6. **Bloqueo en la cabeza de la partición.** La clave del mensaje es el id de la búsqueda (`ScreeningService.cs:314`), así
   que las fuentes rápidas caen detrás de AM. Como `Running` empieza al publicar, el cupo de una fuente queda tomado
   mientras su mensaje espera en Kafka. Con 5 concurrentes, el paralelismo efectivo fue de 1,8 de 3 bucles.
7. **Crear una búsqueda supera el objetivo de D-4** (p95 < 500 ms) desde 5 solicitudes simultáneas: unos 2 s, y p95 3,2 s
   a unas 10 solicitudes por segundo. Incluye el viaje por la red corporativa; una solicitud sola tarda 0,4–0,5 s.
8. **Incidente, despliegue sin continuidad:** las primeras 5 solicitudes simultáneas respondieron **502** desde nginx en
   ~690 ms y no crearon nada. No era la carga. El CD de #139 (23:18–23:32 UTC) recreó la API a las 23:28:17, el worker a
   las 23:29:37 y el portal a las 23:31:08. Mientras la API arrancaba, nginx no tenía a quién enviar las solicitudes. Cada
   fusión a `main` deja la API unos segundos fuera de servicio y reinicia el worker; las búsquedas en curso se vuelven a
   entregar. En producción esto requiere un despliegue sin corte.
9. **El navegador aguantó:** SUNAT corrió 40 veces sin desafío (p50 ~2,4 s, máximo 7,9 s) con un solo bucle.
10. **La VM es pequeña y compartida:** 2 vCPU, 7,9 GB de RAM sin swap y ~2,8 GB disponibles en reposo. Comparte el host
    con los contenedores de otras aplicaciones y con el Kafka compartido. Solo el worker tiene límite de memoria
    (1,5 GB); la API y el portal no tienen. Hubo 0 eventos OOM durante la prueba.

Límites: no se midió CPU ni memoria de la VM bajo carga (se repetirá con `docker stats`). El worker se reinició durante
las primeras sondas por el despliegue de #139, lo que infla las esperas del escenario de 5 concurrentes. Los sujetos
ficticios devuelven menos noticias que los reales, así que AM real pesa más. La caché no intervino (0 aciertos). Las
búsquedas quedaron en el cliente `perf-baseline`, que se desactivó al terminar; los tableros de uso deben excluirlo.

## Ráfaga en QA con los pasos 1–4 del ADR 0011 (2026-12-08)

**Método.** La misma ráfaga que la línea base: 120 búsquedas (2 840 fuentes) en 6 olas de 20, una cada 10 s, desde la
sesión del portal, con el cliente `perf-baseline` y sujetos ficticios (dos de cada tres personas, uno empresa con RUC
válido). Sin despliegues en curso: el último CD terminó a las 05:38 UTC y la ráfaga empezó a las 06:16:27 UTC. Opciones
encendidas en QA: `Maintenance:DeadlineFromDispatch`, `Monitoring:LaunchInBackground`, `Outbox:DispatchPolicy =
PriorityFair`, `Monitoring:PacedRelease` y `RateLimiting:Enabled` (60 creaciones por minuto por cliente). El cliente que
envía reintenta los 429 según `Retry-After`. Mismas definiciones que la línea base.

| Métrica | Línea base (2026-12-07) | Pasos 1–4 (2026-12-08) |
| --- | --- | --- |
| Respuestas al crear | 120 × 201 | 120 × 201 y 60 × 429 (`RATE_LIMITED`); las 60 entraron al segundo intento |
| Crear: latencia p50 / p95 | 1,0 s / 3,2 s | 1,5 s / 2,1 s |
| Fin a fin p50 / p95 | 919 s / 926 s | 274 s / 360 s |
| Espera en el outbox p50 / p95 | 556 s / 924 s | 94 s / 326 s |
| Espera en Kafka p50 / p95 | 1 s / 85 s | 3 s / 28 s |
| Duración de la ráfaga (primera creación → última fuente) | > 15 min (expiró) | 7,9 min |
| Rendimiento | ~113 fuentes/min | ~340 fuentes/min (2 680 ejecutadas, 21 min de trabajo) |
| Expiradas | **961 (34 %)** | **0** |
| Resultado de las búsquedas | 102 `CompletedWithErrors` | 113 `Completed`, 7 `CompletedWithErrors` |
| AM p50 / p95 | 20–31 s / 36–45 s | 6,1 s / 9,9 s (44 % del trabajo; ~51 % de las consultas a Google fallaron) |
| CPU de la VM (2 vCPU = 200 %), suma de contenedores | no medida | media 37 %, máximo 154 % |
| CPU del worker / de la API, máximo | no medida | 117 % / 98 % (la API, al recibir las olas) |
| Memoria del worker (límite 1,5 GB) | no medida | de 78 MB a 1,1 GB (74 %) al abrir el navegador; queda en ~945 MB |
| Memoria libre del host, mínimo / carga máxima | ~2,8 GB en reposo | 2,6 GB / 1,46 |

Hallazgos:

1. **Ninguna búsqueda expiró.** Con el plazo contado desde el despacho, la espera en el outbox ya no consume el plazo de la
   fuente. Los únicos errores fueron 7 `SourceUnavailable` de GOBPE.
2. **El límite de creación funcionó como se diseñó.** Las primeras 60 entraron en el primer minuto y las otras 60
   recibieron 429 con `Retry-After`; al reintentar, todas se crearon. La ráfaga se reparte en dos minutos en vez de
   llegar de golpe.
3. **El rendimiento se triplicó, pero ~51 % de las consultas a Google Noticias falló, y AM no lo indica.** AM hizo unas
   440 consultas a Google: por cada sujeto, en-US y es-PE, más la consulta exacta y la libre de las empresas y la
   restringida a `gob.pe`. 226 fallaron en la primera página: 14 con HTTP 429 (`RateLimited`) y 212 con HTTP 503
   (`SourceUnavailable`), ningún tiempo agotado. Todas las peticiones salen de la misma IP, así que lo más probable es
   que Google rechazara la ráfaga como tráfico automatizado; el 503 debe tratarse como límite del proveedor, no como
   caída. Bing respondió, así que las 120 búsquedas de AM
   terminaron `Completed` con menos resultados y sin ninguna marca. Con menos noticias de Google hay menos enlaces que
   resolver y menos artículos que revisar, así que parte de la mejora de AM (p95 de 9,9 s) y del rendimiento no es
   real. Confirma PERF-014 y adelanta el paso 7 del ADR 0011 (ritmo por proveedor, disyuntor y resultado parcial
   visible).
4. **Una ráfaga de 120 interactivas de un solo cliente sigue tardando más que el objetivo interactivo** (p95 < 2 min):
   p95 de 6 min. El objetivo se fijó para una búsqueda individual con una corrida de monitoreo en curso, que esta ráfaga
   no midió; con un solo cliente y una sola clase, la prioridad y el reparto justo no intervienen.
5. **La creación sigue por encima de 500 ms**, pero se midió desde la red corporativa a través del portal, no dentro de
   la red como pide el objetivo.
6. **La CPU no es el techo.** El worker trabajó fuerte solo unos 3 minutos (06:17–06:20) y luego quedó por debajo del
   3 %, mientras la cola terminaba con las fuentes lentas hasta las 06:24. La suma de contenedores nunca llegó a las
   2 vCPU. El final lo marcan el límite global por fuente (ADR 0003) y las fuentes lentas, no la máquina; una segunda
   réplica del worker (paso 6) no acortaría esa cola.
7. **La memoria sí aprieta.** El worker usa ~1,1 GB de su límite de 1,5 GB con el navegador abierto y conserva ~945 MB
   después. Una segunda réplica en esta VM dejaría el host con ~1,5 GB libres; el paso 6 necesita otro host o más RAM.

Límites: falta medir una búsqueda interactiva durante una corrida de monitoreo, que es donde actúan la prioridad y el
reparto justo. Para contar las
consultas fallidas, un `grep 429` no sirve, porque también cuenta los timestamps: hay que agrupar el campo `Reason` de
los mensajes `edition … failed … with …`. Los sujetos ficticios devuelven menos noticias que los reales.

**Google Noticias bloquea la IP de la VM (2026-12-08, 07:47 UTC).** Una sola búsqueda de AM, sin carga, de una empresa
real con muchas noticias, con #152 desplegado: las 3 consultas a Google respondieron HTTP 503; las 2 de Bing, 41 y 37
notas. AM terminó `Completed` en 28 s con `isPartial: true` y el resumen «Partial result: 3 of 5 news queries failed
(Google News)». La misma URL de Google, pedida desde fuera de la VM, respondió 200. El 503 no depende de la carga: Google
rechaza la IP de salida de la VM. Un `curl` a la misma URL desde la VM, fuera del worker y con otro agente de usuario, también recibió 503 (07:58 UTC), así que no depende de las cabeceras de Radar. El ritmo del paso 7 evita insistir, pero no levanta el bloqueo.

## Ráfaga en QA con los pasos 1–5 y 7 del ADR 0011 (2026-12-10)

**Método.** La misma ráfaga: 120 búsquedas (2 840 fuentes) en 6 olas de 20, desde las 15:30:34 UTC, con el cliente
`perf-baseline` y sujetos ficticios. Además de los pasos 1–4, en QA estaban encendidos el mamparo del paso 5
(`Outbox:SlowSources`: AM y GOBPE al perfil `Slow`, con 2 bucles) y el ritmo con disyuntor del paso 7
(`Sources:NewsThrottling`, 120 consultas/min a Google, el disyuntor se abre tras 3 respuestas 429 o 503 seguidas y dura
900 s). Google ya respondía: una búsqueda AM aislada de una empresa real, justo antes, trajo 3 × 100 notas de Google. Esta
vez no se midió `docker stats`.

| Métrica | Pasos 1–4 (2026-12-08) | Pasos 1–5 y 7 (2026-12-10) |
| --- | --- | --- |
| Crear: latencia p50 / p95 | 1,5 s / 2,1 s | 0,7 s / 2,2 s (60 × 429 y reintento, igual que antes) |
| Expiradas | 0 | 0 |
| Perfil `Slow` (AM y GOBPE, 240 fuentes) | compartía el carril `Http` | terminó a los **4,2 min**; espera en el outbox p50 32 s, p95 106 s; GOBPE sin errores (7 antes) |
| AM | 6,1 s / 9,9 s; ~51 % de las consultas a Google fallaron | 0,3 s / 2,1 s; **120 de 120 con `isPartial`**: las 440 consultas a Google, `RateLimited` (disyuntor abierto); Bing respondió las 320 suyas |
| FR | sin errores | **caída**: 57 búsquedas fallaron con `SourceUnavailable` tras 45–60 s cada una (p50 52 s) |
| Trabajo total / de FR | 21 min / — | 62,7 min / **48,7 min (78 %)** |
| Carril `Http` sin FR: espera en el outbox p50 / p95 | 94 s / 326 s (todas las fuentes) | **500 s / 1 327 s** |
| Espera en Kafka p50 / p95 | 3 s / 28 s | 4 s / 73 s |
| Fin a fin sin FR p50 / p95 | 274 s / 360 s (con todo) | 868 s / 1 546 s |
| Última fuente fuera de FR | 7,9 min | 29,4 min |

Hallazgos:

1. **El mamparo funciona.** AM y GOBPE terminaron en 4,2 min, sin esperar al carril `Http`, y GOBPE no tuvo errores.
2. **Una fuente caída se volvió el nuevo bloqueo, y el mamparo no la cubre.** La lista de Francia (FR) no respondió, ni
   desde la VM ni desde fuera (sin respuesta en 45 s). Sin copia en memoria, `CachedValue` volvía a descargar la lista en
   cada búsqueda, una tras otra detrás de su semáforo, y cada búsqueda de FR esperaba el mismo tiempo agotado. Con el
   límite por fuente (ADR 0003) y las particiones compartidas, las fuentes rápidas esperaron detrás de FR: el carril
   `Http` tardó 29 min en lugar de 8. El mamparo solo aísla las fuentes de la lista `SlowSources`, y una fuente que se
   cae se vuelve lenta sin estar en ella. #157 hace que, tras una descarga fallida, las búsquedas fallen al instante
   durante 5 minutos. A las 16:06 UTC quedaban 52 búsquedas solo con FR pendiente, y se cancelaron para no ocupar el
   carril de QA cerca de una hora.
3. **El disyuntor del paso 7 protegió la IP, pero todo AM quedó parcial.** Tres respuestas 429 o 503 seguidas de Google al
   empezar la ráfaga abrieron el disyuntor durante 900 s, y eso cubrió todo el carril AM (4,2 min). A las 16:05 UTC, una
   búsqueda AM aislada volvió a traer 3 × 100 notas de Google, así que esta vez no hubo bloqueo de la IP. El precio fue
   que las 120 búsquedas quedaron marcadas como parciales, solo con Bing. Falta confirmar en el registro del worker
   («Paused the requests to …») qué código abrió el disyuntor y a qué hora.
4. **La creación no cambia:** el límite de 60 por minuto repartió la ráfaga en dos minutos, igual que el 2026-12-08.

Límites: los tiempos del carril `Http` dependen de la caída de FR, así que no muestran el efecto del mamparo en un día
normal. Sin `docker stats`. Los sujetos ficticios casi no tienen noticias (mediana 0 artículos), así que AM no tuvo que
resolver enlaces de Google.

## Pendiente

- Repetir la ráfaga con #157 desplegado y con el registro del disyuntor de Google, y decidir el ritmo de Google
  (`GoogleRequestsPerMinute`, `BreakSeconds`) para que una ráfaga no deje todo AM parcial. Valorar volver a ejecutar AM
  cuando el disyuntor se cierra.
- Repetir con una búsqueda interactiva durante una corrida de monitoreo de `perf-baseline`, con `docker stats` de la VM,
  para medir el objetivo interactivo y decidir el paso 6 del [ADR 0011](adr/0011-patrones-de-capacidad.md).
- Despliegue sin corte en QA y producción: esperar a que la API nueva esté sana antes de retirar la anterior.
- Medir p95 y RSS de AM (PERF-014).
- B3 (lista grande bajo carga), B5 (dos réplicas) y B6 (remojo de 4 h).
- Concurrencia dentro del bucle (cambio de chasis).
- PERF-002 pertenece a WP-09.