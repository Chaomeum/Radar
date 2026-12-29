# Búsqueda y relevancia

Cómo funciona hoy una búsqueda de Radar, de la petición al webhook, y qué mecanismos deciden su velocidad, su reutilización y la
calidad de lo que se entrega. Estado de `main` a 2026-12-16; las rutas son relativas a la raíz del repositorio.

## 1. Recorrido de una búsqueda

### Componentes (C4, nivel 3)

```mermaid
---
title: "Componentes que intervienen en una búsqueda"
---
flowchart TB
    subgraph api["Radar.Api [Contenedor]"]
        ctrl["<b>ScreeningsController</b><br/>[REST]<br/>Valida, Idempotency-Key,<br/>límite por cliente"]:::component
        svc["<b>ScreeningService + SearchPlanner</b><br/>[Dominio]<br/>Fuentes efectivas, Skipped,<br/>caché, outbox"]:::component
        prev["<b>PreviousResultFinder</b><br/>[Reutilización nivel 2]<br/>Adjunta el último resultado completo"]:::component
        relay["<b>OutboxRelay + IOutboxDispatchPolicy</b><br/>[Mensajería]<br/>Fifo, Priority o PriorityFair,<br/>límite global por fuente, plazo"]:::component
        ingest["<b>SearchResultsConsumer + Ingestor</b><br/>[Mensajería]<br/>Guarda payload, hallazgos y evidencias"]:::component
        done["<b>ScreeningCompletion</b><br/>[Dominio]<br/>Cierra el screening y encola el webhook"]:::component
        hook["<b>WebhookDispatcher</b><br/>[Integración]<br/>Firma, reintenta, SSRF"]:::component
        maint["<b>MaintenanceService</b><br/>[Segundo plano]<br/>Expira búsquedas y purga"]:::component
        sql[("<b>SQL Server</b><br/>[Esquema radar]")]:::container
    end

    kafka[["<b>Kafka</b><br/>[Tópicos]"]]:::container

    subgraph wk["Radar.Worker [Contenedor]"]
        cons["<b>SearchRequestConsumer + SearchExecutor</b><br/>[Ejecución]<br/>Plazo, reintentos, semáforo por fuente"]:::component
        reg["<b>SourceScraperRegistry</b><br/>[Strategy]<br/>Un ISourceScraper por fuente"]:::component
        am["<b>AdverseMediaScraper</b><br/>[Fuente AM]<br/>Noticias, lectura, clasificación, hechos"]:::component
        cls["<b>IRiskClassifier</b><br/>[Clasificación]<br/>ReusingRiskClassifier →<br/>taxonomy-v2 o foundry-v1"]:::component
        gate["<b>NewsProviderGate</b><br/>[DelegatingHandler]<br/>Ritmo y disyuntor por host"]:::component
        ev["<b>BlobEvidenceStore</b><br/>[Evidencias]<br/>Sube con hash SHA-256"]:::component
        blob[("<b>Blob Storage</b><br/>[Contenedor privado]")]:::container
    end

    ctrl -- "Crea" --> svc
    svc -- "Pide el resultado previo" --> prev
    svc -- "Una transacción:<br/>screening, búsquedas, outbox" --> sql
    sql -- "Lote pendiente" --> relay
    maint -- "Expira y purga" --> sql
    relay -- "radar.search.requested.{perfil}" --> kafka
    kafka -- "Entrega" --> cons
    cons -- "Resuelve la fuente" --> reg
    reg -- "AM" --> am
    am -- "Clasifica cada nota" --> cls
    am -- "HTTP a Google y Bing" --> gate
    cons -- "Sube evidencias" --> ev
    ev -- "Escribe" --> blob
    cons -- "radar.search.completed / failed" --> kafka
    kafka -- "Entrega" --> ingest
    ingest -- "Guarda" --> sql
    ingest -- "¿Queda algo pendiente?" --> done
    done -- "Encola entrega" --> hook

    style api fill:none,stroke:#2f6fb0,stroke-dasharray:6 4
    style wk fill:none,stroke:#2f6fb0,stroke-dasharray:6 4
    classDef person fill:#08427b,stroke:#052e56,color:#ffffff
    classDef system fill:#1168bd,stroke:#0b4884,color:#ffffff
    classDef container fill:#2f6fb0,stroke:#1f4e7d,color:#ffffff
    classDef component fill:#cfe3f8,stroke:#2f6fb0,color:#0b2540
    classDef ext fill:#666666,stroke:#4d4d4d,color:#ffffff
    classDef proposal fill:#fff4d6,stroke:#b7791f,color:#3d2a00,stroke-dasharray:5 3
```

### Secuencia de principio a fin

```mermaid
sequenceDiagram
    autonumber
    actor App as iHub / portal
    participant API as Radar.Api
    participant DB as SQL Server
    participant Relay as OutboxRelay
    participant K as Kafka
    participant W as Worker
    participant F as Fuente externa
    participant B as Blob Storage

    App->>API: POST /api/v1/screenings (X-Api-Key o Bearer, Idempotency-Key)
    API->>API: Alias de type → Company/Person y validación (ScreeningInput.From)
    API->>DB: ¿Misma Idempotency-Key? (24 h)
    API->>DB: Fuentes del cliente y caché vigente y completa por fuente
    Note over API,DB: Fuente sin datos necesarios → Skipped<br/>Fuente con caché → Completed (fromCache)
    API->>DB: Una transacción: screening, búsquedas Pending y un mensaje de outbox por búsqueda
    API-->>App: 201 + id (o 429 RATE_LIMITED con Retry-After)
    loop cada segundo, lotes de 50
        Relay->>DB: Elige lote (política de despacho, límite global por fuente, plazo)
        Relay->>K: radar.search.requested.{http|browser|slow|python}
        Relay->>DB: Búsqueda → Running (o Expired si el plazo ya pasó)
    end
    K->>W: SearchRequestedMessage
    W->>W: ¿Vencido? → Failed EXPIRED
    W->>F: Consulta (timeout, 2 intentos con espera y jitter)
    W->>B: Evidencias (constancia y páginas)
    W->>K: radar.search.completed (payload, hallazgos, evidencias) o radar.search.failed
    K->>API: SearchResultsConsumer
    API->>DB: Guarda resultado, hallazgos y evidencias (expires_at según cache_ttl_hours)
    alt no quedan búsquedas Pending/Running
        API->>DB: Screening → Completed o CompletedWithErrors, y entrega de webhook
        API-->>App: POST webhookUrl (screening.completed, firmado)
    end
    App->>API: GET /screenings/{id}/results
```

Código: `ScreeningsController.cs:26-60`, `ScreeningService.cs:67-154`, `OutboxRelay.cs:122-228`,
`SearchExecutor.cs:25-170`, `SearchResultsIngestor.cs:74-124`, `ScreeningCompletion.cs:26-108`, `Topics.cs:5-22`.

### Estados de la búsqueda de una fuente

```mermaid
stateDiagram-v2
    [*] --> Skipped: faltan datos que la fuente necesita
    [*] --> Completed: caché vigente (fromCache)
    [*] --> Pending: planificada, en el outbox
    Pending --> Running: el relay la publica
    Pending --> Expired: venció en cola (QueueTimeoutMinutes)
    Running --> Completed: la fuente respondió
    Running --> Failed: sin respuesta tras los reintentos
    Running --> Expired: venció la ejecución (SearchTimeoutMinutes)
    Completed --> [*]
    Failed --> [*]
    Expired --> [*]
    Skipped --> [*]
```

El screening queda `Completed` si todas sus fuentes terminaron bien o con `Skipped`, y `CompletedWithErrors` si
alguna terminó `Failed` o `Expired` (`ScreeningStatus.cs`, `ScreeningCompletion.cs:104-108`).

## 2. Reutilización de búsquedas

Hay dos niveles; ninguno cruza clientes ([ADR 0012](../adr/0012-reutilizacion-de-resultados.md)).

| Nivel | Qué reutiliza | Cuándo | Configuración | Estado |
| --- | --- | --- | --- | --- |
| **Caché** | El resultado entero de una fuente para el mismo sujeto | Resultado completo (no parcial), sin vencer (`expires_at`) | `sources.cache_ttl_hours` (AM: 72 h). `refresh: true` la omite | Siempre activa |
| **Resultado previo** (nivel 2) | Las piezas de la última búsqueda: enlaces de Google resueltos y clasificaciones | Hay un resultado completo del sujeto con antigüedad menor a `previousResultMaxDays` y de tamaño ≤ 512 KB | `Radar:Reuse:PreviousResult:Mode` = `Off` / `Shadow` / `On` | `Off` por defecto |
| Entre clientes (nivel 1) | — | — | — | En pausa: falta uso real y la referencia de Legal |

- **Identidad del sujeto.** `SubjectKey` es el SHA-256 de tipo, país, documento y nombre normalizado, dentro del cliente
  (`ScreeningInput.cs:30-31`). Un homónimo con otro documento es otro sujeto.
- **Un resultado parcial no se reutiliza nunca.** Se guarda con `expires_at = retrieved_at` (`SearchResultsIngestor.cs:88-90`).
- **Decoradores en el worker.**
  - `ReusingLinkResolver` evita las dos peticiones a Google por nota.
  - `ReusingRiskClassifier` evita la llamada al clasificador si la clave coincide: misma entrada, misma versión del
    clasificador y misma taxonomía, sin cruzar el límite de 5 años (`ReusingRiskClassifier.cs:7-15`,
    `AdverseMediaScraper.cs:107-111`).
  - En `Shadow` se clasifica igual y se compara.
  - La métrica es `radar.reuse.items`.
- **Monitoreo.** Usa `refresh` (omite la caché) pero sí el nivel 2: vuelve a consultar a los proveedores y ahorra lo que
  ya se conocía.
- **Pendiente (fase 4 del ADR 0012).** Servir lo guardado cuando un proveedor está caído (*stale-if-error*), la
  retención y la supresión por sujeto.

```mermaid
flowchart TD
    A[Nueva búsqueda de un sujeto en una fuente] --> B{refresh?}
    B -- no --> C{¿Resultado completo y vigente<br/>en este cliente?}
    C -- sí --> D[Completed con fromCache = true<br/>sin llamar a la fuente]
    C -- no --> E
    B -- sí --> E{PreviousResult:Mode ≠ Off<br/>y previousResultMaxDays > 0?}
    E -- no --> G[Búsqueda en vivo]
    E -- sí --> F{¿Resultado previo completo,<br/>misma versión de payload, ≤ 512 KB?<br/>refresh manual lo omite}
    F -- no --> G
    F -- sí --> H[Búsqueda en vivo con Previous:<br/>reutiliza enlaces y clasificaciones con la misma clave]
```

## 3. Filtro por fechas en medios adversos

**Situación actual.** Google Noticias se consulta por ventanas de fecha; Bing, sin rango.

1. AM busca el nombre en Google Noticias y Bing (RSS), en las ediciones que aplican al país
   (`AdverseMediaScraper.cs`, `NewsDateWindows.cs`).
   - Cada consulta de Google se repite por ventana de `googleWindowDays` días (92 por defecto, como mucho 12) dentro de
     `lookbackDays` (**365 días** por defecto), con `after:` y `before:`. Un año son 4 ventanas.
   - Bing no admite un rango arbitrario: se pagina como antes.
2. Junta y deduplica lo que llega y descarta lo publicado antes de `now - lookbackDays`. Las notas **sin fecha pasan**
   el filtro.
3. Las notas que mencionan al sujeto se toman por turnos de cada ventana (la más reciente primero, las sin fecha al
   final) antes de `maxArticles` y `maxClassifications`. Así el tope cubre todo el año y no solo las últimas semanas.
4. La petición (`CreateScreeningRequest`) no tiene un campo de periodo: la ventana es la misma para todos los clientes.

Consecuencias:

- Google recibe unas 4 veces más consultas por sujeto (un sujeto de Perú pasa de 3 a 12: nombre y `site:gob.pe` en
  `es-PE`, y nombre en `en-US`). Si aparecen 429, se activa
  `Radar:Sources:NewsThrottling:Enabled`; `googleWindowDays: 0` vuelve a una sola consulta sin fechas.
- La severidad de los criterios de la taxonomía cuenta 5 años hasta la fecha de la búsqueda. Con un año de ventana,
  todo lo que llega está dentro de ese plazo.

Opciones:

| Opción | Qué hace | Estado |
| --- | --- | --- |
| Periodo opcional en la petición | Filtro de periodo de publicación solo para AM, por ventanas, con contrato aditivo | PR #137 abierto desde el 2026-12-07, sin rebase sobre `main` |
| `after:` y `before:` en la consulta de Google | Una consulta por ventana dentro de `lookbackDays` | Hecho; `googleWindowDays` en `settings` de la fuente |
| Cambiar `lookbackDays` o `googleWindowDays` | Cambia la ventana para todos los clientes | Configurable en la fuente (`PATCH /admin/sources/AM`) |

## 4. Rendimiento: carriles, colas y prioridad

[ADR 0011](../adr/0011-patrones-de-capacidad.md) define siete pasos. El código trae todo **apagado por defecto**. En la
ráfaga de QA del 2026-12-10 ([performance.md](../performance.md)) estaban encendidos los pasos 1–5 y 7.

| Paso | Patrón | Opción | Defecto en código |
| --- | --- | --- | --- |
| 1 | Plazo por etapa (Message Expiration) | `Radar:Maintenance:DeadlineFromDispatch`, `QueueTimeoutMinutes` (60), `SearchTimeoutMinutes` (15) | Apagado |
| 2 | Cola con prioridad y antiinanición | `Radar:Outbox:DispatchPolicy = Priority`, `BulkShare` (0,2) | `Fifo` |
| 3 | Reparto justo por cliente | `Radar:Outbox:DispatchPolicy = PriorityFair` | `Fifo` |
| 4 | Admisión y contrapresión | `Radar:RateLimiting:Enabled` (60 creaciones/min por cliente); `Radar:Monitoring:PacedRelease` (10 abiertas por cliente) y `LaunchInBackground` | Apagados |
| 5 | Mamparo para fuentes lentas | `Radar:Outbox:SlowSources:Enabled` (AM y GOBPE → `radar.search.requested.slow`) | Apagado |
| 6 | Más particiones y réplicas | `Radar:Outbox:TopicPartitions`, `Radar:Worker:Partitions` (3) | Pendiente (operación) |
| 7 | Ritmo por proveedor y disyuntor | `Radar:Sources:NewsThrottling:Enabled` (Google 120/min; pausa tras 3 respuestas 429/503) | Apagado |

### Carriles

```mermaid
flowchart LR
    subgraph API["Radar.Api"]
        I["Interactiva<br/>POST /screenings, portal"] --> O[(outbox_messages<br/>priority, tenant)]
        M["Masiva<br/>lotes de proveedores, monitoreo"] --> O
        O --> P{"IOutboxDispatchPolicy<br/>Fifo · Priority · PriorityFair"}
        P --> L{"¿Fuente bajo su<br/>max_concurrency global?"}
        L -- no --> O
    end
    L -- sí --> R{"Content-Based Router<br/>perfil de la fuente"}
    R --> H[["requested.http<br/>3 bucles"]]
    R --> S[["requested.slow<br/>AM y GOBPE, 2 bucles"]]
    R --> BR[["requested.browser<br/>1 bucle"]]
    R --> PY[["requested.python"]]
```

- **Clases.** Una búsqueda individual es **interactiva**. Los lotes de proveedores y el monitoreo son **masivos**
  (`SearchPriority.cs:1-14`).
- **`Priority`.** Primero salen las interactivas. Las masivas conservan el 20 % de cada lote mientras esperan, así que
  no se quedan sin turno.
- **`PriorityFair`.** Además, dentro de cada clase los clientes se turnan.
- **Límite global por fuente** ([ADR 0003](../adr/0003-limite-global-por-fuente.md)). El relay no publica más
  búsquedas de una fuente que su `max_concurrency` entre todos los workers. El worker además tiene un semáforo por
  proceso.
- **Medición** ([observability.md](../observability.md)): `radar.outbox.oldest_age` (edad del pendiente más antiguo),
  `radar.outbox.pending`, `radar.searches.expired` y la espera en el outbox por clase.

**Resultado medido.** Con los pasos 1–4 no expiró ninguna fuente en la ráfaga de 120 (antes, el 34 %). El mamparo
terminó AM y GOBPE en 4,2 min. Problemas que siguen abiertos:

- Una fuente caída (FR) bloqueó el carril `Http`. #157 la hace fallar al instante durante 5 minutos.
- El disyuntor de Google dejó los 120 resultados de AM como parciales.
- Falta medir con `docker stats` para decidir el paso 6.

## 5. Clasificación de resultados

### Qué decide el nivel de riesgo

1. Cada fuente devuelve **hallazgos** normalizados (`FindingMessage`), con categoría y severidad, y un `payload`
   propio.
2. El nivel de riesgo del screening es la **severidad más alta** entre sus hallazgos: `None`, `Low`, `Medium` o `High`
   (`RiskLevel.cs`).
3. Listas y registros deciden por **cotejo de nombres**. `NameSimilarity` da una puntuación de 0 a 100 con *token sort*
   y *token set*, ajustada por los tokens que comparten (`NameSimilarity.cs:3-90`). El umbral lo fija cada fuente.
4. AM y GOBPE deciden con un **clasificador** (`IRiskClassifier`):

| Versión | Cómo | Costo | Cuándo |
| --- | --- | --- | --- |
| `taxonomy-v2` | Busca los términos de la taxonomía (`risk_categories`, `risk_terms`) en el título y en los fragmentos que mencionan al sujeto. Detecta el involucramiento: acusado, investigado, sentenciado, víctima o mencionado. | Ninguno; determinista | Por defecto |
| `foundry-v1` | Modelo en Azure AI Foundry con salida JSON estricta. Decide si la nota trata del sujeto, si es adversa, las categorías con su severidad y su criterio, el involucramiento, la fecha del hecho, un resumen y una cita textual. `store = false`. | Por nota clasificada | Con `Radar:Classification:Foundry:Enabled` y un endpoint. Si falla, esa nota cae a `taxonomy-v2` y queda `fallbackReason` |

Cada hallazgo guarda `classifierVersion`. Cambiar de versión no mezcla resultados en la reutilización ni en los tableros.

### Fallos y resultados parciales

- `SourceFaultClassifier` separa por causa:
  - 401, 403 y 429: la fuente bloquea.
  - 408 y 5xx: la fuente está caída.
  - Otro 4xx: la fuente cambió.

  Solo se reintenta lo reintentable, dentro del presupuesto de tiempo (`SourceFaultClassifier.cs:53-100`).
- Si falla un proveedor de AM y otro responde, el resultado sale con `isPartial: true` y el `errorCode` de cada edición.
  «0 notas adversas» no es concluyente, y el portal y la constancia lo dicen.

## 6. Cómo se asegura que una noticia es relevante

```mermaid
flowchart TD
    R["RSS de Google y Bing<br/>nombre del sujeto, ediciones del país"] --> D1[Deduplicar entre proveedores]
    D1 --> W{"¿Publicada dentro de lookbackDays?<br/>sin fecha: pasa"}
    W -- no --> X1[Descartada]
    W -- sí --> M{"¿El extracto menciona al sujeto?<br/>puntuación ≥ 0,5"}
    M --> K["Ordenar por mención y fecha<br/>tope maxArticles = 60"]
    K --> G[Resolver enlaces de Google y volver a deduplicar]
    G --> T["Descargar y quedarse solo con<br/>los fragmentos que lo mencionan"]
    T --> N{"¿Lo menciona?"}
    N -- no --> X2["subject_not_mentioned<br/>sin clasificar"]
    N -- sí --> C["Clasificar: hasta maxClassifications = 30<br/>el resto: classification_limit"]
    C --> A{"¿Trata del sujeto, es adversa<br/>y relevance ≥ 0,6?"}
    A -- no --> X3[Revisada, no es hallazgo]
    A -- sí --> F["Agrupar en hechos:<br/>misma URL canónica, o mismo título ±2 días"]
    F --> H["Hasta maxFindings = 20 hechos<br/>un hallazgo por categoría, MatchCount cuenta hechos"]
    H --> E["Constancia con lo revisado y lo descartado<br/>+ página de cada nota adversa"]
```

Controles contra el ruido, que salen del [ADR 0015](../adr/0015-precision-de-hallazgos.md):

- **Mención no es conducta.** Si la persona solo está mencionada, la severidad de las categorías de conducta queda
  como máximo en Baja. Las declaraciones sobre el delito en general («cero tolerancia», «lucha contra») cuentan como
  mención.
- **Vínculos no son conducta.** Los vínculos de PEP o con el gobierno, los litigios y «otros» siguen como hallazgos,
  pero no son adversos. El resumen separa `conductCount` de `governmentLinkCount`.
- **Un hecho cuenta una vez.** Las copias sindicadas y el mismo comunicado de GOBPE publicado por varias entidades se
  fusionan y conservan todas las URL.
- **Trazabilidad.** Cada hallazgo lleva la cita, la fecha y la URL. La constancia incluye lo descartado y el motivo, y
  el analista puede auditar por qué una nota no subió.
- **Conjunto de referencia.** Hay titulares etiquetados en español e inglés. Una regla nueva entra solo si no empeora
  ese conjunto. `foundry-v1` tiene su evaluación aparte, que se corre a mano
  (`tests/Radar.UnitTests/Fixtures/foundry-v1-cases.json`).

Límites conocidos:

- No se pondera la reputación del medio ni hay una lista de medios excluidos.
- No hay retroalimentación del analista (marcar falso positivo). Está fuera de alcance del ADR 0012 y queda para un ADR
  de ciclo de vida de los hallazgos.
- Con `taxonomy-v2`, la decisión depende de términos. Una nota adversa redactada sin ellos puede no subir. Es el caso
  que mejora `foundry-v1`, o la etapa de interpretación propuesta en
  [Extensibilidad e IA](extensibilidad-e-ia.md#ia-para-interpretar-los-resultados).
