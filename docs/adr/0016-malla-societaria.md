# ADR 0016: malla societaria y beneficiario final

- **Estado:** Propuesta. No se implementa nada que dependa de las decisiones pendientes.
- **Fecha:** 2026-12-16

## Contexto

La especificación de dominio «Malla societaria» (borrador del 2026-12-16, fuera del repositorio) pide que Radar, además
de buscar a un tercero en fuentes públicas, construya su **red de propiedad y administración**, calcule sus
**beneficiarios finales** (BF) y proponga a quién más investigar. En resumen pide:

1. **Malla.** Nivel 0 el tercero, nivel 1 sus socios, accionistas y administradores, nivel 2 los de estos. Modelo
   FollowTheMoney, exportable a BODS.
2. **Relaciones con declaraciones.** Cada relación de propiedad o de administración guarda quién la declara: fuente,
   fecha de captura, evidencia original con SHA-256 y confianza `oficial`, `declarado` o `extraido`.
3. **Cálculo del BF.** Participación efectiva ≥ 10 %: se multiplica a lo largo de un camino y se suman los caminos (la
   suma está marcada [PENDIENTE legal]). Poda por debajo del 1 % y profundidad máxima 3 ([PENDIENTE ADR]). El
   resultado es `determinado`, `parcial` o `no_determinable`, con 10 casos de prueba obligatorios.
4. **Plan de búsqueda.** Radar propone a los vinculados que conviene investigar y el usuario confirma el plan antes de
   lanzar las búsquedas.
5. **Identidad.** Dos registros son la misma persona o empresa solo si coincide el documento exacto. El nombre solo
   produce candidatos; nunca se fusiona por nombre.
6. **Fuentes.** SUNAT (padrón y consulta RUC), RNP del OSCE, SMV, DJI de la Contraloría, SUNARP, declaración del
   propio tercero, SII de Chile e IGJ de Argentina.
7. **Prohibiciones.** No automatizar la publicidad registral de SUNARP sin un ADR, no resolver CAPTCHA, no usar el
   registro de BF de SUNAT ni centrales de riesgo, registrar cada fuente nueva en el catálogo, no usar datos personales
   reales en desarrollo ni en pruebas.
8. **Registro.** Registro inmutable de quién consultó qué y con qué propósito, y rectificación de datos.

Este ADR compara la especificación con lo que Radar ya tiene (código en `main`, 2026-12-16) y propone cómo aplicarla
por fases.

## Qué ya tenemos

| Necesidad de la especificación | Lo que existe en Radar | Dónde |
| --- | --- | --- |
| Investigar a varios vinculados en una búsqueda | `radar.screening_subjects` admite varios sujetos por búsqueda, con `role` y `ordinal`. Hoy solo se usa el rol `Subject`. | `ScreeningService.cs:124`, migración `V20261201000000__initial_schema.sql` |
| Presentar resultados por vinculado | La vista de resultados ya agrupa por sujeto y muestra su rol. | `ScreeningQueries.cs:183-192` |
| Evidencia original con hash | Las evidencias se guardan en Blob con `content_hash` (SHA-256). | `BlobEvidenceStore`, `radar.evidences` |
| Quién consultó | `screening_requests.requested_by` y `origin` (`Manual`/`Automatic`). | `V20261207000000__screening_actor_and_document_type.sql` |
| Fuente nueva registrada en catálogo | Una fuente es un `ISourceScraper` más una fila de `radar.sources` por migración. | README, «Agregar una fuente» |
| Investigar a muchos terceros en lote | Las corridas de monitoreo coordinan búsquedas sobre el inventario de terceros (Process Manager, ADR 0011). | `MonitoringRunStarter`, `MonitoringRunFinalizer` |
| Señal de estructura opaca | La categoría de riesgo `OpaqueOwnership` de medios adversos. | README, taxonomía de riesgos |
| Fuentes de partida | `SunatScraper` (datos del RUC), `OsceScraper` (ficha del RNP: sanciones y contratos), `SmvScraper` (sanciones), `ContraloriaScraper` (sancionados), `OffshoreLeaksScraper` (entidades y directivos del ICIJ). | `src/Radar.Sources` |

## Qué falta

- **Grafo de propiedad persistente.** Radar no guarda datos masivos: las listas de sanciones se descargan y se guardan
  en memoria del worker unas horas. La malla necesita tablas nuevas en `radar` para entidades, relaciones y
  declaraciones. La regla «el detalle de una fuente va en el payload y los hallazgos, nunca en tablas por fuente» se
  refiere a resultados de búsqueda; un grafo compartido por varias fuentes es un modelo de dominio nuevo y por eso
  necesita este ADR.
- **Cálculo del BF.** Una biblioteca pura, sin E/S, con los 10 casos de prueba de la especificación.
- **Plan de búsqueda confirmado** por el usuario antes de lanzar las búsquedas de los vinculados.
- **Datos societarios en las fuentes.** Ninguna fuente actual lee socios ni representantes: SUNAT lee solo los datos
  principales del RUC; OSCE, solo sanciones y contratos; SMV y Contraloría, solo sanciones.
- **Propósito de la consulta** en el registro, rectificación y exportación a BODS.

## Conflictos y riesgos

1. **Identidad por documento.** La clave del sujeto (`subject_key`) es el SHA-256 de
   `Tipo|País|Documento|NombreNormalizado` (`ScreeningInput.cs:31`). Incluye el nombre, así que el mismo RUC escrito
   con dos nombres son dos sujetos. Para el grafo hace falta una identidad solo por documento exacto. No se cambia
   `subject_key` (afecta a la reutilización y a los resultados previos): la malla tendrá su propia clave de entidad.
2. **Base compartida entre clientes.** Todo en Radar está aislado por cliente (tenant). La especificación separa una
   base compartida de los datos de cada cliente. Compartir datos entre clientes depende de la misma referencia legal
   escrita que tiene en pausa la fase 2 del ADR 0012. Hasta que exista, el grafo es por cliente.
3. **SUNAT y la prohibición de CAPTCHA.** `SunatScraper` usa un navegador con interfaz (Xvfb) porque el control de
   Cloudflare no se resuelve con Chromium sin interfaz (`SunatScraper.cs:73-75`). Si aparece un CAPTCHA, la búsqueda
   falla sin resolverlo (`SunatScraper.cs:179-180`). No resuelve CAPTCHA, pero evita una protección anti-bot. Antes de
   leer más datos de SUNAT (representantes legales) hay que confirmar que este uso es aceptable, o usar el padrón
   reducido descargable.
4. **OSCE.** No está comprobado si la ficha del RNP que ya consultamos devuelve la conformación jurídica (socios,
   representantes). Se comprueba con datos autorizados, no con terceros reales en desarrollo.
5. **Decisiones pendientes** (sección siguiente). La regla del repositorio es parar y preguntar; no se eligen valores
   por defecto.

## Decisión propuesta

Aplicar la especificación como un **módulo nuevo que reutiliza la búsqueda existente**, sin cambiar el contrato v1 ni
el comportamiento actual, en cinco fases. Cada fase es uno o varios PR pequeños y el comportamiento nuevo queda detrás
de `Radar:Ownership:Enabled`, apagada por defecto.

```mermaid
flowchart LR
    subgraph malla["Módulo nuevo: malla societaria"]
        decl["Declaraciones<br/>fuente, fecha, evidencia, confianza"]
        grafo["Grafo por cliente<br/>entidades y relaciones"]
        calc["Cálculo del BF<br/>biblioteca pura"]
        plan["Plan de búsqueda<br/>confirmado por el usuario"]
    end
    subgraph radar["Radar actual"]
        sources["Fuentes<br/>ISourceScraper"]
        evid["Evidencias en Blob<br/>SHA-256"]
        screening["Búsqueda con varios sujetos<br/>rol por vinculado"]
        results["Resultados por sujeto"]
    end
    sources --> decl
    decl --> evid
    decl --> grafo
    grafo --> calc
    calc --> plan
    plan --> screening
    screening --> results
```

```mermaid
sequenceDiagram
    actor U as Usuario
    participant API as Radar API
    participant G as Grafo
    participant W as Worker
    U->>API: Pide la malla del tercero (RUC)
    API->>W: Consulta fuentes societarias
    W-->>API: Declaraciones con evidencia
    API->>G: Guarda relaciones y declaraciones
    API->>API: Calcula BF y estado del resultado
    API-->>U: Malla, BF y plan propuesto
    U->>API: Confirma el plan
    API->>W: Búsqueda con varios sujetos y su rol
    W-->>API: Resultados por vinculado
```

### Fases

| Fase | Contenido | Depende de |
| --- | --- | --- |
| 0 | Aprobar este ADR y cerrar las decisiones pendientes que bloquean la fase 1. | Legal, dueño del dominio |
| 1 | Biblioteca pura de cálculo del BF con los 10 casos de prueba. Sin E/S, sin base de datos, sin fuentes. | Regla de suma de caminos, umbrales |
| 2 | Tablas del grafo por cliente (entidades con identidad por documento, relaciones, declaraciones) y entrada «declaración del tercero» por API y portal. | Fase 1 |
| 3 | Plan de búsqueda: Radar lo propone, el usuario lo confirma y se lanza una búsqueda con varios sujetos y roles nuevos (`Shareholder`, `BeneficialOwner`, `Director`). Cambio aditivo del contrato. | Fase 2, roles por defecto |
| 4 | Fuentes públicas, una por PR: OSCE (si la ficha trae la conformación), SMV, representantes de SUNAT. Cada una registrada en el catálogo. | Fase 2, revisión legal de cada fuente |

Fuera de alcance mientras no haya un ADR propio: SUNARP, RENIEC, el registro de BF de SUNAT, centrales de riesgo, base
compartida entre clientes y fuentes de Chile y Argentina.

## Decisiones pendientes

| Decisión | Quién | Bloquea |
| --- | --- | --- |
| ¿Se suman los porcentajes de varios caminos hacia la misma persona? | Legal | Fase 1 |
| Umbral de BF, umbral de poda y profundidad máxima | Dueño del dominio | Fase 1 |
| Precedencia entre fuentes cuando se contradicen | Dueño del dominio | Fase 2 |
| Roles que el plan propone por defecto | Dueño del dominio | Fase 3 |
| Uso del navegador con interfaz frente al control anti-bot de SUNAT | Legal, seguridad | Fase 4 (SUNAT) |
| Autorización para SUNARP y convenio con RENIEC | Legal | Fuera de alcance |
| Base compartida entre clientes (misma referencia legal que la fase 2 del ADR 0012) | Legal | Fuera de alcance |

Los cambios que la especificación marca para revisión humana obligatoria (cálculo del BF, identidad, fuentes nuevas,
registro) los revisa el responsable de seguridad o el dueño del dominio antes de fusionar.

## Alternativas descartadas

- **Guardar la malla dentro del payload de cada búsqueda.** No permite cruzar relaciones entre terceros ni rectificar
  una declaración en un solo lugar.
- **Reutilizar `subject_key` como identidad del grafo.** Incluye el nombre y unificaría o separaría entidades por cómo
  se escribe el nombre, lo que la especificación prohíbe.
- **Base compartida desde el principio.** Depende de una decisión legal que no existe.
- **Calcular el BF dentro de las fuentes.** Mezcla la extracción con la regla legal; la biblioteca pura se prueba sola
  y cambia cuando cambie la regla.

## Consecuencias

- La primera entrega útil (fases 1 y 2) no toca fuentes externas ni datos personales reales: se prueba con datos
  sintéticos.
- El contrato v1 solo crece: roles nuevos de sujeto y endpoints nuevos de malla. Los espejos TS y Python se actualizan
  con cada cambio de contrato.
- Una migración nueva por fase, en el esquema `radar`, y los tableros de Power BI no cambian hasta que se decida qué
  exponer en `reporting.v1_*`.
- Queda por comprobar si el contenedor de evidencias es inmutable (WORM), como pide el registro de la especificación.
