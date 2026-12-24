# ADR 0012: reutilización de resultados de fuentes entre búsquedas

- **Estado:** Aceptada. La fase 2 (nivel 1 entre clientes) queda en pausa; ver «Resultado de la fase 0».
- **Fecha:** 2026-12-10

## Contexto

AM concentra el 72–95 % del trabajo HTTP de Radar y es la fuente que más llama al modelo: clasifica hasta
`maxClassifications` (30) notas por búsqueda con `IRiskClassifier` (`AdverseMediaScraper.cs:125-128`). Google Noticias y
Bing responden 429 y 503 bajo carga ([ADR 0011](0011-patrones-de-capacidad.md), paso 7). En la ráfaga de QA del
2026-12-10 ([performance.md](../performance.md)), el disyuntor de Google (900 s en QA) dejó **120 de 120** resultados de AM
parciales, solo con Bing. GOBPE también clasifica con el mismo `IRiskClassifier` (`GobPeScraper.cs:232-253`).

Lo que ya existe y hay que tener en cuenta:

- **Ya hay caché de resultados.** `sources.cache_ttl_hours` (AM: 72 h, `V20261201000100__seed_catalog.sql:33`) fija
  `expires_at` (`SearchResultsIngestor.cs:88`) y `FindCachedResultsAsync` reutiliza el último resultado vigente
  (`ScreeningService.cs:236-252`). Es **por cliente**: busca por el `subject_id` del cliente (`ScreeningService.cs:83`,
  índice `ix_source_results_cache` con `tenant_id`, `V20261201000000__initial_schema.sql:223`), aunque `subject_key` no
  depende del cliente (`ScreeningInput.cs:31`). El portal y la API ya muestran `fromCache` y `retrievedAt`
  (`SourceResultView.cs:13`, `ResultView.cs:13`).
- **Un resultado parcial se reutiliza hoy.** `isPartial` solo vive en el `payload` de AM (`AdverseMediaScraper.cs:173`);
  la API no lo conoce y le da las mismas 72 h que a uno completo (`SearchResultsIngestor.cs:88`).
- **No hay ventanas de fechas.** AM consulta el RSS sin rango y filtra por `lookbackDays` después
  (`AdverseMediaScraper.cs:94-97`; `NewsEdition.cs:47` y `:56`). Google admite `after:` y `before:` en la consulta
  (documentado para la búsqueda web; en el RSS de Noticias funciona, pero sin contrato) y devuelve hasta 100 notas sin
  paginar (`NewsEdition.cs:36-37`). Bing no tiene rango arbitrario (su API solo ofrecía día, semana o mes).
- **Las consultas RSS no son el costo principal.** Son unas 3–5 por proveedor y búsqueda. Cada nota de Google, en cambio,
  cuesta dos peticiones más a `news.google.com` para resolver su enlace (`GoogleNewsUrlResolver.cs:38` y `:45`), hasta
  `maxArticles` (60) notas por búsqueda (`AdverseMediaScraper.cs:101` y `:108`), y cuentan contra el mismo ritmo por host
  (`NewsProviderGate.cs:27-28`). Luego viene una descarga y una clasificación por nota.
- **La clasificación depende del sujeto.** La entrada del clasificador es el sujeto (nombre, tipo, país, documento), los
  fragmentos que lo mencionan y la fecha de la búsqueda (`AdverseMediaScraper.cs:322-339`,
  `FoundryRiskClassifier.cs:172-197`). La salida es una sola: `IsAboutSubject`, `Relevance`, `Involvement`, categorías con
  severidad y criterio, `EventDate`, resumen y cita (`RiskClassification.cs`). La severidad cuenta 5 años hasta la fecha
  de la búsqueda (`Prompts/foundry-v1.txt:13`). Hoy no existe una clasificación de la nota independiente del sujeto.
- **Reglas de arquitectura.** Solo la API toca la base (`InfrastructureTests.cs:12-19`): el worker no puede leer un
  almacén propio. Ninguna tabla lleva el código de una fuente (`MigrationScriptsTests.cs:86-97`).

## Decisión

Radar reutiliza **resultados completos ya guardados** en `source_results`, con una política **por fuente** en el
catálogo, en dos niveles. Es un mecanismo general; AM y GOBPE lo adoptan primero porque son las fuentes que clasifican.
No se agregan tablas ni almacenes nuevos. Todo sale apagado y pasa por modo sombra antes de servir.

### 1. Un resultado incompleto nunca se reutiliza

Se agrega una señal genérica de completitud: `IsPartial` opcional en `SourceScrapeResult` y en `SearchCompletedMessage`,
columna `source_results.is_partial` (migración aditiva) e `isPartial` en `ResultView`, con sus espejos en TS y Python.
AM la llena con lo que ya calcula. Un resultado parcial o con error se guarda con `expires_at = retrieved_at`: no se
reutiliza en ningún nivel. Es una corrección independiente y va primero.

### 2. Política de reutilización en el catálogo

Siguiendo el precedente de `usesRiskTaxonomy` (`ScreeningService.cs:347-348`), cada fuente declara en `settings`:

| Clave | Valores | Por defecto | Efecto |
| --- | --- | --- | --- |
| `reuseScope` | `Tenant`, `Global` | `Tenant` | De quién pueden venir los resultados reutilizados. |
| `previousResultMaxDays` | 0–3650 | 0 (apagado) | Edad máxima del resultado previo que recibe la fuente (punto 4). |

La clave del sujeto es `subject_key` (tipo, país, documento y nombre normalizado): un homónimo con otro documento no
comparte nada. Solo cuentan resultados completos, con el mismo `payload_schema_version` y los mismos `settings` de la
fuente (huella SHA-256).

### 3. Nivel 1: el resultado completo, entre clientes

Con `reuseScope = Global`, `FindCachedResultsAsync` busca también por `subject_key` en otros clientes, dentro del mismo
`cache_ttl_hours`. El resultado **se copia** al cliente que pide (fila nueva con su `tenant_id`, sus hallazgos y sus
evidencias copiadas a su ruta; `SearchRequestedMessage.cs:17`): nunca se apunta a una fila de otro cliente. La copia
conserva `retrievedAt`, así que el cliente ve «reutilizado, verificado el …» con los campos que ya existen. Ahorra toda
la búsqueda: proveedores, descargas y modelo. La lectura entre clientes vive en una sola clase de la API.

### 4. Nivel 2: el resultado previo como entrada de la fuente

Si no hay un resultado reutilizable entero (venció el TTL o es de otro alcance), la API adjunta al mensaje el último
resultado completo del sujeto dentro del alcance y de `previousResultMaxDays`: `SearchRequestedMessage.Previous`
(opcional: `RetrievedAt`, `PayloadSchemaVersion`, `Payload`), con un tope de tamaño
(`Radar:Reuse:PreviousResult:MaxBytes`). La fuente **vuelve a consultar a los proveedores** y decide qué del resultado
previo sigue valiendo. Las fuentes que no lo usan lo ignoran.

Se guarda la nota, no el veredicto: lo que no depende del sujeto se reutiliza libremente y lo que depende se reutiliza
solo con la misma entrada.

| Qué se reutiliza | Qué ahorra | ¿Depende del sujeto? | Condición |
| --- | --- | --- | --- |
| Enlace de Google resuelto | 2 peticiones a Google por nota | No | El mismo enlace. |
| Descarga y fragmentos | 1 descarga por nota | Los fragmentos sí | Misma nota vista hace menos de `articleRefreshDays`. |
| Clasificación | 1 llamada al modelo por nota | Sí | Misma clave de clasificación y sin cruzar un límite de 5 años. |
| Consultas RSS | Nada: se repiten siempre | — | — |

**El ahorro de IA sale solo de la tercera fila.** La clave de clasificación es el SHA-256 de la entrada completa del
clasificador sin la fecha (sujeto tal como llega, artículo y fragmentos), más `IRiskClassifier.Version` y la huella de la
taxonomía enviada. Una clasificación previa se reutiliza si la clave coincide y si `EventDate` (o la fecha de
publicación) más 5 años no cae entre la fecha de la búsqueda previa y la actual; si no, se clasifica de nuevo. Un cambio
de clasificador (por ejemplo, encender Foundry) o de taxonomía cambia la clave: no hace falta un proceso de
re-clasificación. Esto es un **decorador de `IRiskClassifier`** con alcance de búsqueda, que sirve a toda fuente que
clasifique; cada fuente solo aporta cómo leer sus clasificaciones del `payload` previo (AM y GOBPE guardan la clave por
nota, campo aditivo de su `payload` v1).

Cada nota del `payload` indica su origen, `Live` o `Stored`, y `verifiedAt`. Cada resultado sigue siendo su propia copia
congelada en `source_results`: lo que vio el cliente se reproduce aunque después haya otros resultados.

### 5. Proveedor caído: servir lo guardado, sin ocultarlo

Si una edición termina `RateLimited` o `Failed` (por ejemplo, con el disyuntor abierto), la fuente agrega las notas del
resultado previo que venían de ese proveedor, marcadas `Stored` con su `verifiedAt`. El resultado sigue siendo parcial,
así que se avisa al cliente y no se reutiliza (punto 1). Es *stale-if-error*: mejora lo que se entrega sin hacerlo pasar
por completo.

### 6. Reglas de seguridad

- `refresh` pedido por una persona o una aplicación (`ScreeningOrigin.Manual`, «Actualizar con fuentes en vivo») omite
  los dos niveles, como hoy omite la caché (`ScreeningService.cs:81`): es la salida para forzar una clasificación nueva.
- `refresh` del monitoreo (`ScreeningOrigin.Automatic`, `MonitoringRunStarter.cs:395`) omite la caché y el nivel 1, pero
  usa el nivel 2: la fuente vuelve a consultar a los proveedores, así que el monitoreo sigue viendo notas nuevas.
- Si la búsqueda del resultado reutilizable o la copia fallan, la búsqueda sigue en vivo; reutilizar nunca bloquea.
- Interruptores apagados por defecto, por nivel: `Radar:Reuse:SharedResults:Mode` y `Radar:Reuse:PreviousResult:Mode`,
  con valores `Off`, `Shadow` y `On`. En `Shadow` se calcula lo que se habría reutilizado (métricas y, en el nivel 2,
  comparación de la clasificación guardada con la nueva), pero se sirve lo vivo.

### 7. Datos personales: condición previa para producción

Compartir entre clientes resultados sobre personas, que pueden incluir alegatos penales (RGPD art. 10 y la ley peruana de
datos personales, según determine Legal), no se enciende en producción sin:

- una **referencia escrita** de Legal (documento y fecha) que cubra compartir entre clientes y la edad máxima de lo
  compartido; incluye que «verificado el» anterior a la búsqueda revela que alguien ya consultó al sujeto;
- una **retención** acotada para lo que se comparte (`previousResultMaxDays` y una edad máxima para el nivel 1);
- un **procedimiento de supresión** por `subject_key`, con registro de auditoría, que excluya al sujeto de la
  reutilización entre clientes y permita borrar sus resultados.

El alcance `Tenant` no cambia el tratamiento actual y puede encenderse antes.

## Fuera de alcance

La etapa del caso, la re-verificación de casos abiertos, la retroalimentación del analista, las correcciones y la
supresión por hallazgo son funciones de producto. Irán en un ADR aparte («ciclo de vida de los hallazgos de medios
adversos»), que puede apoyarse en el nivel 2.

## Despliegue por fases

Cada fase es uno o más PRs pequeños que dejan `main` liberable. Al final de cada una, testers humanos validan con un
conjunto de referencia (sujetos con resultado esperado, homónimos incluidos).

| Fase | Entrega | Criterio para seguir | Desarrollo |
| --- | --- | --- | --- |
| 0 | **Medir.** Consulta de solo lectura: búsquedas AM y GOBPE en vivo que repiten `subject_key` a 3, 7, 30 y 90 días, en el mismo cliente y en otro; tamaño del `payload` (`DATALENGTH`); notas y clasificaciones repetidas por sujeto. | Repetición suficiente (umbral en «Decisiones pendientes»). Si la repetición entre clientes es baja, no se hace la fase 2; si toda es baja, se detiene aquí. | 0,5–1 día |
| 1 | Completitud genérica (punto 1). | — | 2–3 días |
| 2 | Nivel 1 entre clientes, en `Shadow` y luego `On`. **En pausa** (resultado de la fase 0). | Aciertos en sombra; referencia de Legal para producción. | 4–6 días |
| 3 | Nivel 2: `Previous`, decorador del clasificador, reutilización en AM y GOBPE, origen por nota; en `Shadow`. | Coincidencia de la clasificación reutilizada con la nueva ≥ umbral. | 7–10 días |
| 4 | Nivel 2 en `On`, *stale-if-error* (punto 5), retención y supresión. | Ahorro medido en QA. | 3–4 días |
| 5 | Opcional: spike de `after:` en Google para pedir solo lo reciente. | Solo si, tras la fase 4, las consultas RSS siguen causando los 429. | 1–2 días |

Total: **17–26 días de desarrollo**, unas 4–6 semanas de calendario con revisión, CI y pruebas humanas. Con la fase 2
en pausa: 13–20 días.

### Resultado de la fase 0 (2026-12-10)

Radar solo corre en QA; no hay producción. En 90 días, sin el cliente de pruebas de carga, QA tiene 3 búsquedas en vivo
de AM y 3 de GOBPE, sin ninguna repetición de `subject_key`. El umbral no se puede evaluar con uso real. El `payload` de AM
mide 27 KB en promedio y 296 KB como máximo; el de GOBPE, 34 KB como máximo.

Dos búsquedas AM del mismo sujeto, con 36 minutos de diferencia, muestran lo que ahorraría el nivel 2:

| Qué | Coincide |
| --- | --- |
| Notas | 89 de 99 |
| Clasificaciones de notas clasificadas en ambas | 51 de 55 idénticas |
| Enlaces de Google resueltos | 48 de 72 (unas 96 peticiones a Google) |

QA clasifica con `taxonomy-v1` (Foundry apagado), así que hoy el ahorro medible en QA es de peticiones a Google, no de
llamadas al modelo.

Decisión:

- **La fase 2 queda en pausa.** No hay evidencia de repetición entre clientes y necesita la referencia de Legal (punto 7).
  Se reevalúa con la consulta de la fase 0 cuando haya uso real.
- **La fase 3 sigue, con alcance `Tenant`.** La repetición en el mismo cliente está garantizada por diseño: el monitoreo
  vuelve a buscar toda la cartera de proveedores (semanal por defecto) con `Refresh = true` (`MonitoringRunStarter.cs:395`).
  Por eso el monitoreo usa el nivel 2 (punto 6). El alcance `Tenant` no cambia el tratamiento de datos actual.
- **Tope de `Previous`: 512 KB**, por encima del máximo medido de AM.

## Pruebas

Con Testcontainers (nunca excluidas de CI), salvo las del decorador, que son unitarias:

- un resultado parcial no se reutiliza (falla hoy);
- con alcance `Tenant` nada cruza clientes; con `Global`, el cliente B recibe una copia con su `tenant_id` y sus evidencias;
- homónimos: otro documento, otro `subject_key`, nada se comparte;
- `refresh` manual omite los dos niveles; `refresh` del monitoreo omite la caché y el nivel 1 pero usa el nivel 2; un
  fallo de la búsqueda o de la copia deja la búsqueda en vivo;
- `settings` o `payload_schema_version` distintos no reutilizan;
- la clasificación se reutiliza con la misma clave y no con otro clasificador, otra taxonomía u otro nombre, ni al cruzar
  un límite de 5 años;
- con el disyuntor abierto, las notas guardadas de Google salen como `Stored` y el resultado sigue parcial;
- un `payload` previo por encima del tope no se adjunta;
- los campos nuevos del contrato se leen y se ignoran en TS y Python.

## Métricas

`radar.reuse.results` (por fuente, alcance y resultado: `hit`, `miss`, `shadow_hit`), `radar.reuse.items` (por fuente y
tipo: `resolution`, `download`, `classification`; resultado: `reused`, `live`, `mismatch`) y `radar.reuse.stale_served`.
Miden el ahorro de llamadas al proveedor y al modelo y detectan diferencias antes de servir.

## Alternativas descartadas

- **Ventanas de cobertura por sujeto.** No existen hoy; Bing no admite rango y en Google dividir 10 años multiplica las
  consultas de la primera búsqueda, justo lo que provoca los 429. Además, el costo está en las notas, no en las consultas.
- **Tablas propias de AM** (`am_*`). Fallan `MigrationScriptsTests.cs:86-97`, duplican `source_results` y el worker no
  puede leerlas.
- **Un almacén global nuevo de notas y clasificaciones.** Duplica datos personales sin ahorrar más que el nivel 2, que usa
  los resultados ya guardados. Se reevalúa si el tamaño del `payload` previo no cabe en el mensaje.
- **Partir el clasificador** en hechos de la nota y veredicto del sujeto. Son dos llamadas y un prompt nuevo, sin ahorro
  en la primera búsqueda.
- **Caché en memoria del worker.** Se pierde en cada despliegue, que reinicia el worker
  ([performance.md](../performance.md), hallazgo 8 de la línea base).
- **Solo subir `cache_ttl_hours`.** Sirve notas recientes viejas y no reutiliza nada nota a nota.

## Consecuencias

- Menos peticiones a Google (sobre todo resoluciones de enlaces) y menos llamadas al modelo en sujetos ya consultados,
  incluido el monitoreo, que repite proveedores del mismo cliente.
- Un resultado parcial deja de reutilizarse, también en la caché actual.
- Las fuentes que clasifican reciben el resultado previo: el mensaje crece, con un tope.
- Un error de clasificación puede llegar a más clientes; lo acotan la clave por versión, el modo sombra y `refresh`.
- La copia entre clientes conserva la grafía del nombre de quien originó la consulta en el `payload` y el informe.
- Ninguna reutilización garantiza que un dato siga siendo cierto: solo dice cuándo se verificó, y Radar lo muestra.

## Decisiones pendientes

| Decisión | Quién | Propuesta |
| --- | --- | --- |
| Referencia escrita de Legal para compartir entre clientes, incluida la inferencia por «verificado el» | Legal y Jhon | Requisito antes de `Global` en producción |
| Edad máxima de lo compartido y procedimiento de supresión | Legal y negocio | 365 días; exclusión por `subject_key` con auditoría |
| Umbral de la fase 0 para seguir | Jhon | ≥ 20 % de búsquedas en vivo que repiten `subject_key` en 30 días. Sin uso real en QA: decide la fase 2 cuando lo haya |
| Fuentes con `Global` y `previousResultMaxDays` | Jhon | AM y GOBPE; 365 días; listas no (ya tienen su copia local) |
| Copiar evidencias entre clientes o solo referenciarlas | Jhon | Copiar, para conservar la ruta por cliente |
| Tope de tamaño de `Previous` | Jhon | Resuelta: 512 KB (máximo medido de AM: 296 KB) |
| Modo sombra en QA con clientes reales o de prueba | Jhon | Datos de prueba primero |
