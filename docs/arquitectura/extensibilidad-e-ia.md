# Extensibilidad e IA

Cómo se agregan funciones a Radar sin romper lo que ya funciona, qué IA usa hoy y dónde conviene integrarla para
interpretar mejor los resultados. Estado de `main` a 2026-12-16. Las secciones 4 y 5 son **propuestas**: no existen
en el código.

## 1. Puntos de extensión

| Para agregar… | Se implementa | Se registra | Lo comprueba |
| --- | --- | --- | --- |
| Una fuente | `ISourceScraper` (`SourceCode`, `SearchAsync`) en `src/Radar.Sources/<Fuente>/` | `AddRadarSources` (`ServiceCollectionExtensions.cs:61-73`) y una fila en `radar.sources` con una migración nueva | `SourceCatalogTests.cs:27-59`: cada fuente del catálogo tiene su scraper y su perfil, y ninguna se ejecuta dos veces |
| Un carril de ejecución | Un valor de `ExecutionProfile` y su tópico (`ExecutionProfile.cs:3-19`, `Topics.cs`) | `Radar:Worker:Profiles` y los bucles por perfil (`WorkerOptions.cs:58-82`) | Contrato aditivo con espejos en TS y Python |
| Un clasificador | `IRiskClassifier` (`IRiskClassifier.cs:4-15`) con su `Version` | Inyección de dependencias (`ServiceCollectionExtensions.cs:243-262`) | La versión forma parte de la clave de reutilización y de cada hallazgo |
| Un canal de aviso | `INotificationChannel` (`Handles`, `PublishAsync`) | `RadarApiConfiguration.cs:270-272` (hoy: en la app, webhook y correo) | Se escribe en la misma transacción que el cambio que avisa |
| Un evento de webhook | Un tipo en `WebhookEvents.cs:10-20` | — | Esquema JSON versionado en `contracts/webhooks` |
| Un informe | El modelo en `ScreeningReportBuilder` y el render en PDF por separado | `ScreeningReportService.cs:10-39` | — |
| Un filtro de monitoreo | `MonitoringScope` versionado (`MonitoringScope.cs:10-84`) | — | — |
| Una pantalla del portal | Una página con carga diferida en `web/src/app/pages/<x>/` | `app.routes.ts` | `check-conventions.mjs` (400 líneas, tokens de color, `ui-pager`) y presupuesto de 700 kB del bundle inicial |
| Un mensaje de Kafka | Un tipo en `Radar.Contracts` con `SchemaVersion` y cabecera `.v1` | `EventTypes.cs:3-15` | JSON en camelCase, enums como texto, nulos omitidos (`ContractJson.cs:4-25`) |

Detalle de cada fuente: en `source_results.payload` (JSON con `payload_schema_version`) y los hallazgos normalizados en
`findings`. **Nunca hay tablas por fuente** (`MigrationScriptsTests.cs`).

## 2. Qué protege la extensibilidad

```mermaid
flowchart TB
    subgraph Reglas["Pruebas de arquitectura: fallan el CI"]
        D["Dirección de dependencias<br/>Contracts ← Sources ← Execution ← Worker; Api"]
        I["Quién toca qué<br/>DB: solo Api · Kafka y Blob: adaptadores · navegador: Sources"]
        E["Endpoints<br/>/api/v1, [Authorize] + política, [TenantScoped], claves explícitas"]
        M["Migraciones<br/>V{fecha}__nombre.sql, esquema radar, tablas genéricas"]
        L["Idioma, una clase por archivo, XML summary, UTF-8"]
    end
    subgraph Practicas["Prácticas de entrega"]
        F["Interruptor apagado por defecto<br/>(patrón de opciones)"]
        X["Expandir y contraer<br/>contratos y base"]
        V["Versionar el modelo de decisión<br/>classifierVersion, payload_schema_version"]
        S["Modo sombra antes de servir<br/>Off · Shadow · On"]
    end
    Reglas --> OK["Una función nueva no rompe<br/>a las anteriores ni a los integradores"]
    Practicas --> OK
```

Interruptores que ya existen. Sirven de plantilla para una función nueva:

| Opción | Por defecto |
| --- | --- |
| `Radar:Classification:Foundry:Enabled` | `false` |
| `Radar:Reuse:PreviousResult:Mode` | `Off` |
| `Radar:Outbox:DispatchPolicy` | `Fifo` |
| `Radar:Outbox:SlowSources:Enabled` | `false` |
| `Radar:Sources:NewsThrottling:Enabled` | `false` |
| `Radar:Maintenance:DeadlineFromDispatch` | `false` |
| `Radar:RateLimiting:Enabled` | `false` |
| `Radar:Monitoring:PacedRelease` | `false` |
| `Radar:Monitoring:LaunchInBackground` | `false` |
| `Radar:ApiKeys:Enabled` | `false` |

## 3. IA que ya existe

Radar usa IA en un solo punto: **clasificar cada nota** de medios adversos y GOBPE con `foundry-v1`.

```mermaid
sequenceDiagram
    autonumber
    participant AM as AdverseMediaScraper
    participant RC as ReusingRiskClassifier
    participant FC as FoundryRiskClassifier
    participant TX as TaxonomyRiskClassifier
    participant AF as Azure AI Foundry

    AM->>RC: ClassifyAsync(sujeto, nota, fragmentos, taxonomía)
    alt clasificación guardada con la misma clave (nivel 2 en On)
        RC-->>AM: Clasificación guardada
    else
        RC->>FC: ClassifyAsync
        FC->>AF: Responses API, JSON schema estricto, store=false, timeout 30 s
        alt respuesta válida
            AF-->>FC: isAboutSubject, relevance, isAdverse, categorías, involvement, eventDate, summary, evidenceQuote
            FC-->>AM: foundry-v1
        else error, timeout, filtro de contenido o JSON inválido
            FC->>TX: ClassifyAsync
            TX-->>AM: taxonomy-v2 + fallbackReason
        end
    end
```

- **Entrada:** fecha de la búsqueda, sujeto (tipo, nombre, país, documento), nota (título, medio, fecha, URL) y solo
  los fragmentos que mencionan al sujeto. El prompt está versionado en
  `src/Radar.Sources/Classification/Prompts/foundry-v1.txt`.
- **Garantías:**
  - salida estructurada;
  - si la IA falla, la búsqueda no falla: vuelve al clasificador determinista;
  - tope de notas clasificadas por búsqueda (`maxClassifications` = 30);
  - la versión queda en cada hallazgo.
- **No existe:** embeddings, resúmenes generativos del screening ni presupuesto de costo por búsqueda. El resumen de
  hoy es código determinista (`AdverseMediaScraper.cs:485-512`).
- **Estado:** apagado en QA. Encenderlo es una decisión de costo y de datos, porque envía titulares y fragmentos a un
  modelo ([ADR 0015](../adr/0015-precision-de-hallazgos.md#alternativas-descartadas)).

## 4. IA para interpretar los resultados

**Sí ayuda**, si **interpreta y no decide**. El analista hoy lee conteos, niveles y una lista de hallazgos por fuente.
Lo que le cuesta es unir las piezas:

- ¿Las notas hablan del mismo hecho que la lista de sanciones?
- ¿El homónimo de la lista es el sujeto?
- ¿Qué tiene que revisar primero?

Eso es interpretación sobre datos que Radar ya tiene: `FindingMessage`, el `payload` de cada fuente,
`RiskClassification` y las evidencias.

### Principios

1. **El nivel de riesgo sigue siendo determinista.** La IA no cambia `riskLevel`, `MatchCount` ni los hallazgos: agrega
   una capa de lectura. Así, el resultado sigue siendo reproducible y auditable, y los integradores no ven cambiar el
   contrato.
2. **Fundamentada.** Solo puede citar hallazgos y evidencias que recibió, por su ID. Radar valida que cada cita exista;
   una salida con citas inventadas se descarta.
3. **El texto de las fuentes no es de confianza.** Las noticias pueden contener instrucciones (*prompt injection*).
   Por eso: salida con esquema estricto, sin herramientas y con el contenido externo delimitado como datos.
4. **Versionada y medida.** Cada salida lleva `interpreterVersion`. Un conjunto de referencia con sujetos reales y
   homónimos se evalúa antes de cada versión, igual que el *golden set* del ADR 0015.
5. **Apagada, luego en sombra, luego encendida.** Se usa el mismo `Off · Shadow · On` que el ADR 0012. En `Shadow` se
   calcula y se guarda, pero no se muestra.
6. **No bloquea.** Si la IA falla o tarda, el screening cierra y el webhook sale igual. La interpretación llega
   después, como dato adicional.

### Opciones, en el orden recomendado

| # | Idea | Qué aporta al analista | Dónde entra | Esfuerzo |
| --- | --- | --- | --- | --- |
| A | **Encender `foundry-v1`** en un cliente piloto | Menos falsos positivos y negativos por nota: decide por significado y no por términos. Da el criterio del Mapeo y una cita. | Ya existe: `IRiskClassifier` | Configuración, evaluación y decisión de datos |
| B | **Síntesis del screening** | Un resumen ejecutivo por sujeto con hechos agrupados entre fuentes, contradicciones y qué revisar primero, con citas a los hallazgos | Etapa nueva después del cierre | Un ADR y 3–4 PR pequeños |
| C | **Desambiguación de homónimos** | Para cada coincidencia de lista o registro: «probablemente el mismo sujeto / probablemente otro» y el motivo (documento, país, fecha, cargo) | Dentro de la etapa B, o como clasificador por coincidencia | Después de B |
| D | **Preguntas sobre el resultado** | El analista pregunta («¿hay sentencias firmes?») y la respuesta cita las evidencias | Portal, sobre la síntesis guardada | Después de B; necesita UX |

Las «dos ideas» de IA dentro del flujo encajan en **A** (mejor clasificación de cada nota) y **B/C** (interpretación
del conjunto). Se pueden hacer en ese orden: A no requiere código y B reutiliza su infraestructura (cliente de
Foundry, identidad, red y evaluación).

### Propuesta B: etapa de interpretación

Encaja en la arquitectura sin romper sus reglas:

- la API sigue siendo la única que toca la base;
- el worker no tiene estado;
- el mensaje es aditivo;
- todo sale detrás de un interruptor.

```mermaid
---
title: "Propuesta: interpretación del screening (no existe todavía)"
---
flowchart LR
    subgraph api["Radar.Api [Contenedor]"]
        direction TB
        done["<b>ScreeningCompletion</b><br/>[Existe]<br/>Al cerrar, encola también la<br/>interpretación si está activa"]:::component
        outbox["<b>OutboxRelay</b><br/>[Existe]<br/>Publica en<br/>radar.screening.interpretation.requested"]:::component
        store["<b>InterpretationIngestor</b><br/>[Nuevo]<br/>Valida citas y guarda en<br/>screening_interpretations"]:::proposal
        view["<b>GET /screenings/{id}/interpretation</b><br/>[Nuevo]<br/>ReadScreenings, [ApiKeyAccess]<br/>solo si se decide"]:::proposal
    end
    subgraph wk["Radar.Worker, perfil Ai [Contenedor]"]
        int["<b>IResultInterpreter</b><br/>[Nuevo, Strategy]<br/>FoundryResultInterpreter.<br/>Sin IA: no hace nada"]:::proposal
    end
    af["<b>Azure AI Foundry</b><br/>[Sistema externo]"]:::ext
    sql[("<b>SQL Server</b>")]:::container

    done -- "Mensaje con hallazgos y extractos<br/>(tope de tamaño)" --> outbox
    outbox -- "Kafka" --> int
    int -- "JSON schema, store=false" --> af
    int -- "radar.screening.interpreted<br/>(Kafka)" --> store
    store -- "Guarda" --> sql
    view -- "Lee" --> sql

    style api fill:none,stroke:#2f6fb0,stroke-dasharray:6 4
    style wk fill:none,stroke:#2f6fb0,stroke-dasharray:6 4
    classDef person fill:#08427b,stroke:#052e56,color:#ffffff
    classDef system fill:#1168bd,stroke:#0b4884,color:#ffffff
    classDef container fill:#2f6fb0,stroke:#1f4e7d,color:#ffffff
    classDef component fill:#cfe3f8,stroke:#2f6fb0,color:#0b2540
    classDef ext fill:#666666,stroke:#4d4d4d,color:#ffffff
    classDef proposal fill:#fff4d6,stroke:#b7791f,color:#3d2a00,stroke-dasharray:5 3
```

```mermaid
sequenceDiagram
    autonumber
    participant API as Radar.Api
    participant K as Kafka
    participant W as Worker (perfil Ai)
    participant AF as Azure AI Foundry
    participant IH as iHub / portal

    API->>API: Screening Completed → webhook screening.completed (como hoy)
    API->>K: radar.screening.interpretation.requested<br/>(sujeto, hallazgos con ID, extractos, versiones)
    K->>W: Mensaje
    W->>AF: Prompt versionado + datos delimitados
    AF-->>W: { resumen, hechos[{findingIds}], homónimos[{findingId, veredicto, motivo}], prioridades }
    W->>K: radar.screening.interpreted (o .failed con motivo)
    K->>API: Ingesta
    API->>API: ¿Cada findingId pertenece al screening? Si no, descartar
    API->>API: Guardar con interpreterVersion y modo (Shadow u On)
    opt Mode = On
        API-->>IH: Webhook screening.interpreted (evento nuevo, aditivo)
        IH->>API: GET /screenings/{id}/interpretation
    end
```

Por qué así:

- **Un perfil `Ai` propio** ([Bulkhead](https://learn.microsoft.com/en-us/azure/architecture/patterns/bulkhead)). La
  latencia del modelo no frena las fuentes, igual que el carril `Slow`.
- **Después del cierre**
  ([Asynchronous Request-Reply](https://learn.microsoft.com/en-us/azure/architecture/patterns/asynchronous-request-reply)).
  No alarga el tiempo de respuesta ni el webhook actual.
- **Strategy**, como `IRiskClassifier`. Un proveedor de modelo distinto es otra implementación.
- **Tabla genérica** `screening_interpretations` (screening, versión, modo, JSON, fecha). No toca `findings` ni `source_results`.
- **Contrato aditivo.** Hay un endpoint nuevo, un evento nuevo y campos opcionales; los integradores que no los usan no
  notan nada.

Medición en `Shadow`, antes de encender:

- Exactitud de las citas: el 100 % debe existir. Es un requisito duro.
- Acuerdo del veredicto de homónimos con el analista en el conjunto de referencia.
- Latencia p95 y costo por screening.
- Tasa de fallos y de salidas descartadas.

## 5. Decisiones que necesita la IA

| Decisión | Quién | Propuesta |
| --- | --- | --- |
| ¿Se pueden enviar datos de personas (nombre, documento, alegatos) a Azure AI Foundry? ¿En qué región y con qué retención? | Legal y Jhon | Requisito antes de A y B en producción. Datos mínimos: sin documento si no hace falta. |
| Presupuesto por screening (llamadas y tokens) | Jhon | Tope por configuración; al superarlo, sin interpretación y con motivo |
| ¿La interpretación se expone a iHub o solo al portal? | Jhon e iHub | Primero el portal; la API para claves, después |
| Conjunto de referencia: sujetos, homónimos y resultado esperado | Analistas de EY | 50–100 casos en español e inglés, versionados con las pruebas |
| ¿La interpretación aparece en el PDF? | Negocio | Sí, como sección marcada «generado con IA, revisar las evidencias» |
| ¿Se activa `foundry-v1` en un cliente piloto? | Jhon | Sí, con la evaluación de `foundry-v1-cases.json` antes y después |

Siguiente paso sugerido: un ADR «Interpretación de resultados con IA» que fije estos principios y la opción B, y un
spike que corra la síntesis en `Shadow` sobre las búsquedas de QA.
