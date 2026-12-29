# 03 — Servicios: fichas, acoplamiento y veredicto

Fase 3. Una ficha por desplegable y el veredicto argumentado (Mantener / Fusionar / Dividir / Convertir en módulo).

## 1. Métrica de acoplamiento de cambios (git)

Comando reproducible (ejecutado en `2ab0970`; Python no está instalado en el equipo de auditoría, por eso Node):

```js
// node - < script.js   (desde la raíz del repositorio)
const {execSync}=require('child_process');
const out=execSync('git log --since="6 months ago" --no-merges --name-only --pretty=format:@@%h',{encoding:'utf8',maxBuffer:1e8});
const comp=f=>f.startsWith('src/Radar.Api/')?'api'
  :(f.startsWith('src/Radar.Worker/')||f.startsWith('src/Radar.Execution/')||f.startsWith('src/Radar.Sources/'))?'worker'
  :(f.startsWith('src/Radar.Contracts/')||f.startsWith('contracts/'))?'contracts'
  :f.startsWith('workers/python/')?'python':f.startsWith('web/')?'web':null;
// cuenta commits que tocan código, los que tocan > 1 componente y los pares
```

Resultado **[Hecho]**:

| Métrica | Valor |
| --- | --- |
| Commits en la ventana | 199 |
| Commits que tocan código de algún componente | 166 |
| Commits que tocan más de un componente (api, worker, contracts, python, web) | **65 (39,2 %)** |
| Commits por componente | web 98 · api 82 · worker 52 · contracts 32 · python 16 |

| Par | Commits juntos |
| --- | --- |
| api + web | 38 |
| api + contracts | 31 |
| api + worker | 31 |
| contracts + web | 22 |
| contracts + worker | 14 |
| web + worker | 13 |
| api + python | 11 |
| contracts + python | 8 |
| python + worker | 8 |
| python + web | 6 |

Lectura:

- **Advertencia de muestra.** El historial de código empieza el 2026-12-01 (`git log --pretty=%ad -- src | tail -1`), así que
  "6 meses" son ~16 días de actividad intensa de dos autores (107 y 91 commits, `git shortlog -sn`). La cifra describe una fase
  de construcción, no un régimen estable **[Hecho]**.
- 31 de 32 commits de `contracts` tocan también la API: el contrato evoluciona a la par que su único productor de solicitudes;
  es lo esperado en un repositorio único con un equipo único **[Inferencia]**.
- 11 de 16 commits de Python tocan la API y 8 el worker .NET: el worker Python casi nunca cambia solo. Varios commits que lo
  tocan son transversales a todo el repositorio (p. ej. PR #205, #158, #84, #88) **[Hecho]**.
- Un 39 % de cambios transversales en un único repositorio con un único equipo no es un problema por sí mismo; **sí** lo sería si
  cada componente tuviera ciclo de despliegue propio. Hoy todos se publican juntos como una versión (`cd.yml:3`) **[Hecho]**.

## 2. Fichas

### 2.1 API (`src/Radar.Api`)

| Aspecto | Contenido |
| --- | --- |
| Responsabilidad | API pública v1, administración, portal BFF, persistencia, outbox, ingesta de resultados, monitoreo, notificaciones (webhook y correo), reportes PDF/Excel |
| Datos que posee | Todo el esquema `radar` (única con acceso a SQL, `InfrastructureTests.cs:9-62`) |
| Interfaz | REST `/api/v1/...` versionado (regla en ArchitectureTests); productor/consumidor Kafka |
| Tamaño | 349 archivos `.cs`; carpetas más grandes: Infrastructure 83, Admin 64, Monitoring 42, Screening 38, Suppliers 31, Email 25 **[Hecho]** |
| Puntos calientes | `RadarDbContext.cs` 526 líneas; `OutboxRelay.cs` 431; `MonitoringRunStarter.cs` 427; `MonitoringScheduleService.cs` 387; `ScreeningService.cs` 367; `RadarApiConfiguration.cs` 316 **[Hecho]** |
| Acoplamiento interno | `Monitoring` usa clases internas de `Screening` y `Suppliers` directamente; consultas EF en controladores (`src/Radar.Api/Results/EvidencesController.cs:26-43`, `src/Radar.Api/Admin/ApplicationCatalogController.cs:19-24`) **[Hecho]** |
| Escalado | 9 servicios en segundo plano en el mismo proceso, cada uno con interruptor (ADR 0004); pruebas multiinstancia `tests/Radar.IntegrationTests/Messaging/MultiInstanceTests.cs` **[Hecho]** |

**Veredicto: Mantener**, como monolito modular. Razones: posee todos los datos transaccionales; partirla obligaría a
transacciones distribuidas o a duplicar el outbox; el equipo es de dos personas **[Inferencia]**. Lo que sí conviene es hacer
explícitas las fronteras internas (módulos con interfaz pública) y poder desplegar los roles de fondo como otra instancia del
mismo binario con interruptores — ya soportado por ADR 0004.

### 2.2 Worker .NET (`src/Radar.Worker` + `Radar.Execution` + `Radar.Sources`)

| Aspecto | Contenido |
| --- | --- |
| Responsabilidad | Consumir solicitudes, ejecutar 64 scrapers (HTTP y Chromium), clasificar medios adversos, subir evidencias, publicar resultados |
| Datos que posee | Ninguno persistente salvo evidencias en Blob (escritura) **[Hecho]** |
| Interfaz | Solo Kafka (contratos en `Radar.Contracts`) **[Hecho]** |
| Puntos calientes | `AdverseMediaScraper.cs` 633 líneas; `FoundryRiskClassifier.cs` 624; `GobPeScraper.cs` 340; `SearchExecutor.cs` 300 **[Hecho]** |
| Justificación de separarlo | Frontera de seguridad: procesa contenido web no confiable con un navegador y no tiene credenciales de SQL; perfil de recursos distinto (Chromium + Xvfb, `src/Radar.Worker/Dockerfile:25,46-48`) **[Hecho]** |
| Riesgos | Subida a Blob y publicación a Kafka no son atómicas: un fallo entre ambos deja blobs huérfanos (`SearchExecutor.cs:158-177`) **[Inferencia]**. Ante una reentrega, el worker vuelve a ejecutar la búsqueda (la API sí descarta el duplicado por `ResultId`, `SearchRequestedMessage.ResultId` y `SearchResultsIngestor.cs:196-198`) **[Inferencia]** |

**Veredicto: Mantener**. Es un límite de despliegue justificado (seguridad y recursos), no un microservicio por moda. La
eventual división Http/Browser en dos unidades (ARCH-009) sigue pendiente de D-11 y de mediciones (`docs/audit/backlog.md:40,76`).

### 2.3 Worker Python (`workers/python`)

| Aspecto | Contenido |
| --- | --- |
| Responsabilidad | Ejecutar fuentes del perfil `Python`; hoy solo INTERPOL (`workers/python/radar_worker/registry.py:25-28`) **[Hecho]** |
| Estado | Fuente desactivada (`V20261205000100__deactivate_interpol.sql:1-3`); imagen publicada y **no desplegada** (`cd.yml:78-81`) **[Hecho]** |
| Por qué existe | "Si una fuente necesita Python (por ejemplo, por un anti-bot)" (`README.md:1045-1047`); INTERPOL usa `curl_cffi` con suplantación de huella TLS de Chrome (`workers/python/radar_worker/sources/interpol.py:117`); el CEJ/PJ (Radware + captcha) se reservó para él (`README.md:1522`) **[Hecho]** |
| Costo | Duplica normalización y similitud de nombres (`workers/python/radar_worker/matching.py:1-70`), cliente Kafka, Blob, configuración, Dockerfile, job de CI y escaneo Trivy; 16 commits, 11 arrastrados por cambios en la API **[Hecho]** |
| Valor hoy | 0 búsquedas en QA (sin consumidor desplegado) **[Inferencia]** a partir de lo anterior |

**Veredicto: Convertir en módulo (fusionar con el worker .NET) o retirar, salvo que se apruebe un uso que solo Python
resuelva**. El único motivo técnico documentado es la evasión anti-bot (huella TLS), que es justamente lo que el hallazgo
HAL-002 pide revisar legalmente. Si se aprueba el modelado de malla societaria con FollowTheMoney/nomenklatura (ver
[05-stack.md](05-stack.md)), Python pasaría a tener una razón de dominio y el veredicto cambiaría a **Mantener como servicio
de ingesta y resolución de entidades**. Decisión vinculada a D-11 y a la pregunta P-05 de [09](09-preguntas-abiertas.md).

### 2.4 Portal web (`web/`)

| Aspecto | Contenido |
| --- | --- |
| Responsabilidad | UI de operadores, administradores EY y rol `Client` (ADR 0007) |
| Interfaz | Consume la API REST; modelos TS escritos a mano (`web/src/app/entities/radar.models.ts` 732 líneas, `web/src/app/core/api/radar-api.ts` 762) sin generación ni verificación contra OpenAPI **[Hecho]** |
| Calidad | Componentes standalone y signals, convenciones verificadas por script (máx. 400 líneas en pages/widgets), axe-core **[Hecho]** |
| Acoplamiento | 38 commits junto a la API: cada cambio de contrato se replica a mano **[Hecho]** |

**Veredicto: Mantener**. Añadir generación o verificación de tipos desde OpenAPI para eliminar la deriva manual.

### 2.5 Bibliotecas

- `Radar.Contracts`: **Mantener**. Sin dependencias, con JSON Schema y pruebas de contrato contra Python.
- `Radar.Execution` y `Radar.Sources`: **Mantener** como bibliotecas del worker. `Radar.Sources` es el lugar natural para la
  política de fuentes (ver HAL-002 y ADR propuesto 0002).

## 3. Resumen de veredictos

| Desplegable | Veredicto | Condición que lo cambiaría |
| --- | --- | --- |
| API | Mantener (monolito modular) | Ninguna previsible a corto plazo |
| Worker .NET | Mantener | D-11: dividir Http/Browser si las mediciones lo piden |
| Worker Python | Convertir en módulo / retirar | Aprobación de FtM/nomenklatura para malla societaria, o fuente legalmente aprobada que solo Python resuelva |
| Portal web | Mantener | — |
