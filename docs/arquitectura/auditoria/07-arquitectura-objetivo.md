# 07 — Arquitectura objetivo

Fase 6. Opciones, recomendación, módulos, encaje de las funcionalidades futuras, C4 L2 objetivo y escenarios de calidad.

## 1. Opciones

| | **A. Monolito modular + workers actuales** | **B. Núcleo modular + servicio de ingesta separado** | **C. Microservicios por capacidad** |
| --- | --- | --- | --- |
| Descripción | La API se reorganiza en módulos por capacidad con fronteras ejecutables (ArchUnit) y una sola base con esquemas o prefijos por módulo. Los workers .NET siguen siendo la unidad de ejecución de fuentes | Igual que A, pero la ingesta (scraping, base compartida, resolución de entidades) sale a un servicio con su propia base, alimentada por los workers y consultada por el núcleo | Un servicio por capacidad (screening, casos, malla, monitoreo, clientes) con su propia base |
| Pros | Reutiliza el outbox y las transacciones locales; menor costo; encaja con dos personas y un solo ciclo de despliegue (`cd.yml:3`); las reglas de arquitectura ya existen | Aísla la base compartida (modo light) de los datos de clientes por construcción; permite Python para resolución de entidades si se aprueba | Escalado y despliegue independientes |
| Contras | La separación base compartida / datos de cliente depende de disciplina (pruebas) y no de infraestructura | Segunda base y consistencia eventual entre ingesta y núcleo; más operación | Transacciones distribuidas, 39 % de cambios ya cruzan componentes ([03](03-servicios.md)); inviable con el equipo actual |
| Costo | L (incremental) | XL | XL+ |

## 2. Recomendación

**Opción A ahora, con una puerta preparada hacia B para el módulo de Ingesta.** Justificación:

- No hay monolito distribuido que deshacer: la API ya posee todos los datos y los workers no tocan SQL ([04](04-hallazgos.md),
  lista mínima).
- La API ya está organizada por capacidad; falta hacer ejecutables las fronteras (HAL-013), lo que es incremental.
- Los riesgos principales son de cumplimiento y de dominio (HAL-001…HAL-010), no de despliegue: separar servicios no los
  resuelve.
- El stack recomendado es .NET ([05](05-stack.md)); B solo se justifica si se aprueba Python para resolución de entidades
  (ADR propuesto 0007) o si el modo light necesita una base físicamente separada por decisión legal (ADR propuesto 0006).

## 3. Módulos por capacidad (hipótesis validada contra el código)

| Módulo | Responsabilidad | Datos de los que es dueño | Interfaz pública | Origen en el código actual |
| --- | --- | --- | --- | --- |
| **Clientes y acceso** | Clientes (tenants), aplicaciones, usuarios, roles, claves de API, asignación de fuentes por cliente | `tenants`, `applications`, `application_tenants`, `application_catalog`, `application_api_keys`, `users`, `portal_user_tenants`, `tenant_sources`, `tenant_logos` | Atributo `[TenantScoped]`, políticas `RadarPolicies`, API admin | `src/Radar.Api/Admin`, `Infrastructure/Security` |
| **Ingesta de fuentes** | Catálogo de fuentes, política de acceso, ejecución (workers), resultados crudos, evidencias, base compartida del modo light | `sources`, `source_changes`, `source_search_calls`, `source_results`, `evidences`, Blob de evidencias; futura base compartida | Mensajes Kafka `radar.search.*`; consulta «resultado vigente de X en fuente F» | `src/Radar.Sources`, `src/Radar.Execution`, `src/Radar.Api/Results` |
| **Búsqueda y screening** | Recibir una solicitud, planificar fuentes, consolidar hallazgos y nivel de riesgo | `subjects`, `screening_requests`, `screening_subjects`, `source_searches`, `findings` | `POST/GET /api/v1/screenings`; evento interno «screening terminado» | `src/Radar.Api/Screening` |
| **Casos y evidencia** (nuevo) | Caso de revisión, disposición del analista por hallazgo, comentarios, informe firmado, bitácora con finalidad | `cases`, `case_findings`, `dispositions`, `query_log` | `/api/v1/cases`; informe PDF | `src/Radar.Api/Reports` (parte) |
| **Malla societaria** (nuevo) | Entidades y relaciones de propiedad y control, beneficiario final | `entities`, `relationships` (formato FtM) | `GET /api/v1/subjects/{id}/network` | — |
| **Análisis con IA** | Clasificación de medios adversos, extracción, evaluación; registro de modelo y prompt | Prompts versionados, conjuntos de evaluación, metadatos de clasificación | `IRiskClassifier` | `src/Radar.Sources/Classification` |
| **Monitoreo** | Programar re-screenings y notificar cambios | `monitoring_settings`, `monitoring_schedules`, `monitoring_windows`, `monitoring_runs`, `monitoring_run_exclusions`, `notifications`, `email_deliveries`, `webhook_deliveries` | Usa la interfaz pública de Screening y Casos, nunca sus internos | `src/Radar.Api/Monitoring`, `Notifications`, `Email` |
| **Proveedores** (encontrado, no estaba en la hipótesis) | Cartera de terceros por cliente, carga masiva | `suppliers`, `supplier_changes`, `supplier_imports`, `supplier_import_errors` | `/api/v1/suppliers` | `src/Radar.Api/Suppliers` |

La hipótesis del encargo se valida con un ajuste: **Proveedores** existe y es un módulo propio (cartera del cliente), distinto
de Monitoreo.

## 4. Cómo entran las funcionalidades futuras sin casos especiales

```mermaid
flowchart LR
  req["Solicitud<br/>sujeto + plan + finalidad"] --> plan{"Plan de búsqueda"}
  plan -->|light| shared["Consulta a la base compartida<br/>(resultados vigentes por fuente)"]
  plan -->|due diligence| live["Ejecución en vivo<br/>(workers)"]
  plan -->|due diligence + malla| live
  live --> shared
  shared --> findings["Hallazgos normalizados"]
  live --> findings
  findings --> case["Caso + revisión del analista"]
  case --> report["Informe trazable"]
  findings --> mon["Monitoreo: diferencia contra el último caso"]
```

- **Modo light frente a due diligence = dos planes sobre el mismo pipeline.** `SearchPlanner` ya decide qué fuentes aplican
  (`src/Radar.Api/Screening/SearchPlanner.cs:11-69`) y ADR 0012 ya reutiliza resultados vigentes. Light = plan «solo
  resultados vigentes de la base compartida, sin ejecución en vivo»; DD = plan «en vivo + revisión obligatoria en un Caso».
  No hace falta un segundo flujo.
- **Base compartida.** Contiene solo datos de fuentes públicas (resultados y evidencias por fuente y sujeto). Nunca contiene
  quién buscó, la finalidad, las carteras ni las conclusiones; esos datos son del cliente (Búsqueda, Casos, Proveedores).
  Requiere decisión legal (ADR propuesto 0006; ADR 0012 ya dejó en pausa la reutilización entre clientes).
- **Malla societaria.** Fuente(s) de registros mercantiles alimentan entidades y relaciones FtM en el módulo Malla; el
  screening de cada entidad relacionada es un screening normal con origen `Network`. Sin especificación aún (HAL-010).
- **Monitoreo.** Ya reutiliza Screening (`MonitoringRunStarter.cs:368-395`); en el objetivo compara contra el último Caso y
  solo notifica hallazgos nuevos no revisados.

## 5. C4 nivel 2 objetivo

```mermaid
flowchart TB
  subgraph Usuarios
    op["Operador / analista"]
    cli["Aplicación cliente"]
  end
  web["Portal web (Angular)"]
  subgraph API["API Radar (.NET, monolito modular)"]
    acc["Clientes y acceso"]
    scr["Búsqueda y screening"]
    cas["Casos y evidencia"]
    net["Malla societaria"]
    mon["Monitoreo"]
    sup["Proveedores"]
    ing["Ingesta: catálogo, política de fuentes,<br/>base compartida, outbox"]
  end
  subgraph Ejecucion["Ejecución (sin acceso a SQL)"]
    wk["Worker .NET<br/>Http / Browser"]
    ai["Análisis con IA<br/>(biblioteca en el worker)"]
    pyer["Servicio Python de resolución FtM<br/>(solo si ADR 0007 se acepta)"]
  end
  kafka[["Kafka (TLS)"]]
  sql[("SQL Server<br/>esquemas por módulo")]
  blob[("Blob evidencias<br/>retención por política")]
  kv[("Key Vault")]
  foundry["Azure AI Foundry<br/>(con aprobación D-8)"]

  op --> web --> API
  cli --> API
  API --> sql
  API --> kafka --> wk
  wk --> kafka
  wk --> ai -.-> foundry
  wk --> blob
  kafka -.-> pyer -.-> kafka
  API --> kv
  wk --> kv
  mon --> scr
  scr --> cas
  net --> scr
  scr --> ing
```

## 6. Escenarios de atributos de calidad

| # | Atributo | Escenario medible | Cómo se verifica |
| --- | --- | --- | --- |
| QS-1 | Aislamiento | Un usuario o clave del cliente A nunca obtiene datos de búsquedas, casos, proveedores o evidencias del cliente B: 0 respuestas distintas de 404/403 en la suite de aislamiento, que cubre el 100 % de endpoints `[TenantScoped]` | Prueba de integración generada desde las rutas + regla ArchUnit sobre `IgnoreQueryFilters` (HAL-011) |
| QS-2 | Trazabilidad | Un hallazgo emitido hoy se puede reproducir 5 años después: evidencia íntegra (hash SHA-256 coincide), fuente, fecha de captura, versión del productor, modelo y prompt | Prueba de restauración trimestral de una muestra; campos de HAL-008 |
| QS-3 | Privacidad | La solicitud de supresión de un titular elimina o anonimiza sus datos de cliente en ≤ 15 días hábiles, con constancia en la bitácora | Operación de supresión + prueba de integración (HAL-003) |
| QS-4 | Privacidad | 0 ocurrencias de nombre o documento del sujeto en logs | Prueba que inspecciona plantillas de log + muestreo en QA (HAL-005) |
| QS-5 | Cumplimiento | 100 % de las fuentes activas tienen registro de base legal, ToS y método de acceso aprobado; una fuente sin registro no puede activarse | Validación en `SourceSettingsRules`/catálogo + prueba (HAL-002) |
| QS-6 | Auditoría | 100 % de las consultas registran quién, cuándo, sobre quién y con qué finalidad | Restricción NOT NULL tras la transición + prueba (HAL-004) |
| QS-7 | Disponibilidad de fuentes | Un cambio de estructura en una fuente activa se detecta en ≤ 24 h, antes de que lo reporte un cliente | Job de humo diario con alerta (HAL-012) |
| QS-8 | Rendimiento | Screening light p95 ≤ 5 s; DD con fuentes Http p95 ≤ 2 min, medido en QA con la carga de ADR 0011 | Métricas `ForensicHub.Radar.Pipeline` |
| QS-9 | Fiabilidad | Ante la caída de un worker o una reentrega, ninguna búsqueda se pierde ni se duplica en resultados o evidencias | Pruebas de outbox/ingesta + HAL-016 |
| QS-10 | Modificabilidad | Añadir una fuente nueva toca solo `Radar.Sources` + una migración + su prueba; 0 cambios en la API | Regla de incorporación de fuentes (`README.md:1018-1049`) + revisión de PR |
| QS-11 | Calidad de IA | Activar o cambiar un clasificador solo si la evaluación da precisión ≥ umbral acordado por categoría en el conjunto verificado | Job de evaluación (HAL-022) |
| QS-12 | Seguridad | Ningún secreto en el repositorio ni en migraciones; rotar una credencial de fuente no requiere desplegar | TruffleHog + Key Vault (HAL-001, HAL-019) |

## 7. ADR propuestos

Borradores en [adr/](adr/) con estado «Propuesto»:

| ADR | Título | Hallazgos |
| --- | --- | --- |
| [0001](adr/0001-monolito-modular.md) | Monolito modular con fronteras ejecutables | HAL-013, HAL-021 |
| [0002](adr/0002-politica-de-acceso-a-fuentes.md) | Política de acceso a fuentes (ToS, anti-bot, captcha) | HAL-002, HAL-006 |
| [0003](adr/0003-retencion-y-supresion.md) | Retención y supresión de datos personales | HAL-003, HAL-016 |
| [0004](adr/0004-bitacora-de-consultas-con-finalidad.md) | Bitácora de consultas con finalidad | HAL-004 |
| [0005](adr/0005-modelo-de-caso-y-revision.md) | Modelo de Caso y revisión del analista | HAL-009, HAL-008 |
| [0006](adr/0006-base-compartida-para-modo-light.md) | Base compartida para el modo light | HAL-010, HAL-018 |
| [0007](adr/0007-frontera-python-followthemoney.md) | Frontera Python / FollowTheMoney | HAL-017, HAL-010 |
| [0008](adr/0008-estructura-documental.md) | Estructura documental | HAL-015, HAL-025, HAL-029 |

Al aceptarse, cada uno se renumera y se mueve a `docs/adr/` (siguiente número libre: 0016).
