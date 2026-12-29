# Traspaso: estado de Integrity Radar

Corte: **2026-12-18**, `main` en `8b83e6b`. Todo lo que dice este documento se comprobó en el código, en GitHub o en
las mediciones de QA citadas, en esa fecha. Lo que no se puede comprobar desde el repositorio está marcado como
**no comprobado**. Este documento no repite lo que ya explican otros: los enlaza.

## 1. Por dónde empezar

| Necesitas | Lee |
| --- | --- |
| Retomar la consolidación del motor, pruebas y seguimiento de fuentes | [Backlog del motor](backlog-motor.md) |
| Levantar en local, endpoints, configuración, despliegue, cómo agregar una fuente | [README](../README.md) |
| Cómo funciona hoy la búsqueda, la seguridad y la extensibilidad, con diagramas C4 y de secuencia | [docs/arquitectura](arquitectura/README.md) |
| Por qué se decidió cada cosa | [ADR 0001–0015](adr/) |
| Hallazgos de la auditoría técnica y su avance | [docs/audit/backlog.md](audit/backlog.md) |
| Mediciones de capacidad en QA | [docs/performance.md](performance.md) |
| Fuentes implementadas, desactivadas y por qué | [docs/sources-coverage.md](sources-coverage.md) |
| Métricas, alertas y registros | [docs/observability.md](observability.md) |
| Vocabulario | [docs/glossary.md](glossary.md) |
| Reglas para personas y agentes (arquitectura, secretos, ramas, PR) | [.github/copilot-instructions.md](../.github/copilot-instructions.md), `.github/instructions/`, y las skills `fix-audit-finding` y `verify-radar` en `.github/skills/` |

## 2. Estado actual

- **Entornos.** Solo QA. No hay stg ni producción (README, «Límites conocidos»).
- **Despliegue a QA (2026-12-18).**
  - El `cd` de `8b83e6b` terminó en verde: verificación, cuatro imágenes publicadas, y `api`, `worker` y `web`
    desplegados.
  - La imagen `python` se publica pero no se despliega (`cd.yml:3`; D-1).
- **CI/CD en runners de EY.** Desde #213, los jobs directos corren en el grupo `ey_linux_custom_latest_2_8_vnet`.
  - La lista de IP permitidas de `ey-org` bloquea los runners hospedados por GitHub: antes de #213, los jobs se quedaban
    en cola.
  - Los workflows reutilizables están fijados a `fv-repository-workflow@ce668af` (`ci.yml:19`, `cd.yml:27`).
- **Qué despliega una fusión.** Una fusión a `main` despliega a QA **salvo** que solo cambie `**.md`, `docs/**`,
  plantillas de issues o `CODEOWNERS` (`cd.yml:9-13`).
- **Pruebas.** En el `cd` de `8b83e6b` pasaron:

  | Suite | Resultado |
  | --- | --- |
  | Arquitectura | 440 |
  | Unitarias | 814, más 1 omitida: la evaluación de Foundry, que necesita credenciales |
  | Integración con Testcontainers | 276 |

  El CI de cada PR corre las tres.

## 3. Interruptores y sus valores por defecto

Casi todo lo construido en las últimas semanas está **apagado en el código** y se enciende por configuración (variables
`Radar__…` en los secretos `APP_ENV_API` y `APP_ENV_WORKER` del entorno `qa`).

**Qué está encendido hoy en QA: no comprobado.** Esos secretos no se leen desde el repositorio. En la ráfaga del
2026-12-10 estaban encendidos los pasos 1–5 y 7 del ADR 0011 ([performance.md](performance.md)).

**API**

| Clave | Por defecto | Qué hace | Origen |
| --- | --- | --- | --- |
| `Radar:Maintenance:DeadlineFromDispatch` | `false` | El plazo de una búsqueda cuenta desde que sale del outbox, no desde su creación; las vencidas no se publican | ADR 0011 paso 1 |
| `Radar:Outbox:DispatchPolicy` | `Fifo` | `Priority`: interactivas antes que masivas, con `BulkShare` reservado. `PriorityFair`: además, turnos por cliente | ADR 0011 pasos 2–3 |
| `Radar:RateLimiting:Enabled` (`CreationsPerMinute` = 60) | `false` | Límite de creación de búsquedas por cliente | ADR 0011 paso 4 |
| `Radar:Monitoring:PacedRelease` / `LaunchInBackground` | `false` / `false` | Libera los proveedores de una corrida al ritmo del cliente / lanza la corrida en segundo plano | ADR 0011 (WP-29) |
| `Radar:Outbox:SlowSources:Enabled` | `false` | AM y GOBPE van al tópico `slow`, con consumidores propios (mamparo) | ADR 0011 paso 5 |
| `Radar:Reuse:PreviousResult:Mode` | `Off` | `Shadow`/`On`: la búsqueda lleva el resultado anterior; AM y GOBPE reutilizan clasificaciones y enlaces resueltos | ADR 0012 fase 3 |
| `Radar:ApiKeys:Enabled` | `false` | Autenticación de aplicaciones (iHub) con `X-Api-Key` | ADR 0013 |
| `Radar:Email:Enabled` / `UserNotifications` | `false` / `false` | Correo (SendGrid o archivo) / invitación y primer inicio de sesión | ADR 0007 |
| `Radar:Outbox`, `Maintenance`, `Webhooks`, `Monitoring`, `Pipeline` `:Enabled` | `true` | Servicios en segundo plano; se apagan por instancia | ADR 0004 |

**Worker**

| Clave | Por defecto | Qué hace | Origen |
| --- | --- | --- | --- |
| `Radar:Sources:NewsThrottling:Enabled` (`GoogleRequestsPerMinute` = 120) | `false` | Ritmo y disyuntor por proveedor de noticias | ADR 0011 paso 7 |
| `Radar:Classification:Foundry:Enabled` + `Endpoint` | `false` | Clasificador `foundry-v1`; sin él, `taxonomy-v2` | ADR 0015, D-8 |
| `Radar:Diagnostics:CaptureCalls` | `false` | Registra cada intento contra cada fuente para el «Historial de ejecuciones» | #197–#199 |
| `Radar:Worker:MaxAttempts` | `2` | Reintento con espera aleatoria (*jitter*) y respeto de `Retry-After` | ADR 0011 |

Fuentes: `MaintenanceOptions.cs:26`, `OutboxOptions.cs:43`, `RateLimitingOptions.cs:10`, `MonitoringOptions.cs:28,36`,
`SlowSourcesOptions.cs:15`, `PreviousResultOptions.cs:21`, `ApiKeyOptions.cs:10`, `EmailOptions.cs:16,37`,
`NewsThrottlingOptions.cs:13`, `FoundryClassifierOptions.cs:30`, `DiagnosticsOptions.cs:12` y `WorkerOptions.cs:39`.

La configuración de cada fuente (`cacheTtlHours`, `lookbackDays`, etc.) está en la base de datos, no en variables de
entorno. Se cambia con `PATCH /api/v1/admin/sources/{code}`.

## 4. Trabajo abierto (PR)

| PR | Qué | Estado | Despliega |
| --- | --- | --- | --- |
| #214 | AM busca el último año en Google Noticias por ventanas de fecha (ver abajo) | CI verde, CLEAN | Sí |
| #211 | ADR 0016 «Malla societaria» (red de propiedad y beneficiario final), **propuesta** en 5 fases detrás de `Radar:Ownership:Enabled` | CI verde, CLEAN | No (solo docs) |
| #212 | Auditoría de arquitectura y plan de mejora en `docs/arquitectura/auditoria/` (hallazgos HAL-001…031, ADR borrador) | CI verde, CLEAN | No (solo docs) |
| #216 | Este documento; corrige la nota «Etapa actual» del README y la fila WP-29 del backlog | CI verde, CLEAN | No (solo docs) |
| #217 | Cambia el host interno de Foundry por un marcador en `.env.example`, el README y un comentario XML | CI verde, CLEAN | Sí (sin cambio de comportamiento) |
| #137 | Filtro de fechas opcional en la petición (otro autor, sin cambios desde el 2026-12-07) | Con conflictos con `main` | — |
| #127 | Límite de arranque de Chromium (otro autor, sin cambios desde el 2026-12-06) | Con conflictos con `main` | — |
| #86, #182, #184 | Dependabot: `node` 25 en `web`, grupo pip, grupo npm | CI verde del 2026-12-14 o anterior, sobre un `main` viejo. Pedir `@dependabot rebase` antes de fusionar | — |
| #181, #183 | Dependabot: `python` 3.13 en el worker Python, grupo nuget | Falla `scan-python-image` (#181) y `verify / Build and test` (#183), CI del 2026-12-14. Revisar antes de fusionar | — |

**Orden recomendado.** Primero #214. Después #211, #212, #216 y #217 en cualquier orden. Decidir si #137 se cierra: #214 cubre el
periodo por defecto, pero no el periodo por petición que propone #137.

### #214: medios adversos, último año por defecto

**Hoy en `main`:**

- Se hace una consulta RSS a Google sin fechas, que devuelve unas 100 notas como máximo.
- Después se descartan las anteriores a `lookbackDays`, que vale 3 650 días (`AdverseMediaScraper.cs:97,623`).

**Con #214:**

- `lookbackDays` pasa a 365 y llega un ajuste nuevo, `googleWindowDays` (92).
- La consulta a Google se divide en ventanas con `after:`/`before:` (máximo 12 ventanas).
- Las notas se intercalan entre ventanas, así que el tope de notas no se queda solo con las recientes.
- Bing no cambia.
- La migración `V20270102100000` cambia AM solo donde `lookbackDays` seguía en `3650`.

**Riesgo:** un sujeto peruano pasa de 3 a 12 llamadas a Google. Con más carga hay más riesgo de 429, que se mitiga con
`NewsThrottling`.

**Reversión** sin desplegar: `PATCH /api/v1/admin/sources/AM` con `googleWindowDays: 0` y el `lookbackDays` que se
quiera.

## 5. Pendientes y bloqueos

**Decisiones abiertas** ([backlog](audit/backlog.md), [informe consolidado §9](audit/99-consolidated-report.md)):

| Decisión | Bloquea |
| --- | --- |
| D-3: aislamiento por aplicación dentro de un cliente | SEC-005 (WP-05) |
| D-8: flujo de datos a Foundry, y D-9: auditoría y retención | WP-31. Foundry sigue apagado, así que hoy no se envían datos de sujetos |
| D-11: unidades de despliegue del worker | ARCH-009 (WP-09) |
| D-17: tamaño máximo de archivo | CODE-009 (WP-30) |
| D-7, D-13, D-16 | Siguen pendientes, sin trabajo bloqueado hoy |

**Paquetes de trabajo bloqueados fuera del código:**

- **WP-02:** rotación de credenciales de terceros por sus dueños.
- **WP-09:** prueba de resistencia B3 en QA y el % de disco libre.
- **WP-11:** TLS/SASL de Kafka, que necesita infraestructura y un cambio del chasis.

**WP-29 (capacidad), en progreso.**

- La fila del backlog dice que #169 está «in review», pero **#169 está fusionado**.
- Falta, según el backlog:
  - la medición en QA con #157;
  - la decisión sobre el ritmo de Google;
  - una búsqueda interactiva durante una corrida de monitoreo, con `docker stats` (script `radar-diag.sh stats 25` de
    la VM, que no está en el repositorio; sin despliegues en curso);
  - el paso 6 del ADR 0011 (más particiones y réplicas; es operación);
  - PERF-003, la concurrencia del bucle, que necesita un cambio del chasis.

**ADR 0012 (reutilización):**

- **Fase 2 (entre clientes): en pausa.** En QA no hay uso real ni hay producción, y hace falta la referencia escrita de
  Legal.
- **Fase 3 (resultado anterior, por cliente): fusionada** (#163, #165, #169) y apagada por defecto. Prueba en `Shadow`
  en QA el 2026-12-11, según el registro del worker:

  | Fuente y dato | Reutilizadas | En vivo | Discrepancias |
  | --- | --- | --- | --- |
  | AM, clasificaciones | 48 | 12 | 0 |
  | AM, enlaces resueltos | 59 | 6 | 0 |
  | GOBPE, clasificaciones | 25 | 0 | 0 |

  Falta decidir el paso a `On`.
- **Fase 4:** pendiente (servir notas guardadas con el disyuntor abierto, retención y supresión).
- **Fase 5** (consultas `after:` a Google si siguen los 429): #214 ya usa `after:`/`before:`, así que conviene
  revisarla con datos después de fusionarlo.

**ADR 0013 (claves de API):** el código está fusionado (#175, #176, #179) y apagado por defecto. Falta, en QA:

- encender `Radar__ApiKeys__Enabled`;
- emitir la clave de iHub desde el portal;
- configurar iHub.

Si ya se hizo: no comprobado.

**Operación:**

- **Registro de la cadena de conexión.** Al arrancar, la API escribía en el registro la cadena de conexión con el host
  SQL y el ID de la identidad administrada (observado en QA el 2026-12-07). Viene del chasis, y `main` sigue en
  `ChassisVersion` 0.1.1 (`Directory.Packages.props`), así que hay que pedir el arreglo en el chasis.
- **Despliegue sin corte:** pendiente; hoy el despliegue reemplaza el contenedor.
- **Power BI:** excluir el cliente `perf-baseline`, desactivado, de los tableros ([performance.md](performance.md)).
  Los tableros de terceros y de uso tienen una decisión abierta en el issue #109.
- **Workflows reutilizables:** volver a fijarlos al `main` de `fv-repository-workflow` cuando se fusione
  ey-org/fv-repository-workflow#9 (sigue abierto).
- **Dependabot:** la actualización de seguridad de `css-what` (transitiva en `web/`) falla con
  `update_not_possible`. Hay que revisar qué paquete la trae.
- **Issues abiertos sin paquete de trabajo:** #78 (varios webhooks por aplicación) y #69 (cobertura pendiente de WP-18).

## 6. Limitaciones conocidas

Las de producto están en el README, «Límites conocidos». Por ejemplo:

- la licencia de Bing RSS no permite uso comercial;
- `taxonomy-v2` no distingue homónimos;
- las definiciones de `foundry-v1` están fijas en el código;
- la entrega es *at-least-once*.

Además:

- **QA es pequeña y compartida.** La VM tiene 8 GB y el worker está limitado a 1 536 MB (`MEMORY_LIMIT_WORKER`).
- **Google Noticias limita la IP de salida de QA.** 503/429 en la ráfaga del 2026-12-08; bloqueo incluso sin carga y
  con `curl` desde la VM ([performance.md](performance.md)). Con el disyuntor encendido, AM devuelve un resultado
  parcial (solo Bing) en vez de fallar.
- **Un resultado parcial nunca se reutiliza** desde la caché (#158).
- **No se comparte nada entre clientes.**
- **Fuentes con perfil Python** (INTERPOL y otras) están desactivadas: su imagen no se despliega
  ([sources-coverage.md](sources-coverage.md)).

## 7. Propuestas sin implementar

| Propuesta | Dónde está | Qué falta para empezar |
| --- | --- | --- |
| IA para interpretar resultados: A (encender `foundry-v1` en un piloto), B (síntesis del screening), C (homónimos), D (preguntas) | [extensibilidad-e-ia.md §4](arquitectura/extensibilidad-e-ia.md#4-ia-para-interpretar-los-resultados) | D-8 (Legal y protección de datos) y un conjunto de evaluación |
| Clasificación híbrida taxonomía + IA (variante de A, ver abajo) | Solo aquí | D-8 |
| Malla societaria (ADR 0016) | PR #211 | Decisiones que lista el ADR: suma de caminos, umbrales, precedencia de fuentes, uso de SUNAT, SUNARP/RENIEC |
| Plan de mejora de arquitectura (E0.x…E5.x) | PR #212 | Fusionar y registrar los pasos como WP-33+ en el backlog |
| Periodo de búsqueda por petición | PR #137 | Decidir frente a #214 |
| Paso 6 del ADR 0011 (particiones y réplicas) | [ADR 0011](adr/0011-patrones-de-capacidad.md) | Medición con `docker stats` |

**Clasificación híbrida (propuesta del 2026-12-18).** No cambia el contrato.

1. La taxonomía revisa todas las notas.
2. La IA solo ve las notas que la taxonomía marca o que quedan ambiguas. Debe responder con los códigos de la taxonomía,
   que van en el esquema como enumeración.
3. La IA decide tres cosas: si la nota trata del sujeto, si es adversa y qué grado de implicación tiene.
4. Si la IA y la taxonomía no coinciden, la nota queda marcada para revisión.

Iría detrás de un modo `hybrid-v1` apagado por defecto: primero en `Shadow` y después contra el conjunto de evaluación.
Necesita en el worker las tres variables `Radar__Classification__Foundry__*` y acceso de la identidad administrada al
recurso de IA.

**Ojo:** la taxonomía de `foundry-v1` está fija en `FoundryRiskClassifier.Taxonomy` (13 códigos). Una categoría nueva
en la base exige una versión nueva del prompt.

## 8. Trampas conocidas (para no repetirlas)

**CI y ramas**

- **PR apilados.** `ci.yml` solo corre en PR contra `main`, y `main` se fusiona con *squash*. Un PR apilado no tiene CI
  y entra en conflicto cuando se fusiona su base. Para rebasarlo: `git rebase --onto origin/main <punta-vieja-de-la-base>`.
- **CHANGELOG.** `[Unreleased]` repite `### Agregado`. Después de resolver un conflicto, comprueba con
  `git diff origin/main -- CHANGELOG.md` que tu entrada aparece una sola vez.
- **Volver a correr el CI no basta.** Un *re-run* de `pull_request` usa el mismo commit de fusión. Para que el CI tome un
  cambio de `main` (por ejemplo, de workflows), actualiza la rama (`gh pr update-branch N`).

**Contratos y pruebas**

- **Campos nuevos en JSON guardado.** `System.Text.Json` exige los `required` al leer. Un campo nuevo en un payload que
  ya está guardado debe ser opcional.
- **Pruebas con métricas.** Los *meters* son estáticos y xUnit corre las clases en paralelo. Los `MeterListener` reciben
  mediciones de otros hilos: acumúlalas en `ConcurrentDictionary` o con `lock` (#210).
- **Datos aleatorios en pruebas.** Un secreto base64url puede contener `_`, y cortar por el último `_` rompía una prueba
  una de cada dos veces (#215). Las fechas de los RSS de prueba deben tener el día de la semana correcto: el parser
  rechaza los incorrectos.

**Imágenes**

- **Trivy en el CD.** El CD usa la caché de capas de GitHub Actions. Una capa cacheada de `apt`/`apk upgrade` puede
  perder un parche nuevo y fallar Trivy en el CD aunque el PR pasara.

**Portal**

- **Presupuesto del bundle inicial: 700 kB.**
  - Las pantallas que cargan al inicio importan `shared/ui` por archivo, no por el barrel.
  - Los popups usan solo `@angular/cdk/overlay`.
  - Lo que no es crítico se carga con `import()` dinámico, no con `@defer`.
- **Convenciones del portal.** `web/scripts/check-conventions.mjs` limita a 400 líneas los archivos de `pages/` y
  `widgets/`, solo permite colores del sistema de diseño y exige `ui-pager` en cada tabla.

## 9. Reglas que no cambian

- Las pruebas de arquitectura no se debilitan: se arregla el código.
- No se excluyen pruebas de integración del CI.
- Primero una prueba que falle; PR pequeños con título *conventional*.
- Ningún secreto, host interno ni ID en el repositorio ni en el texto de los PR. El script de diagnóstico de la VM
  (`radar-diag.sh`) y su salida se quedan fuera del repositorio.
- Las migraciones son nuevas y nunca se editan.
- Los contratos públicos (`Radar.Contracts`, rutas, webhooks, mensajes Kafka) cambian de forma compatible y actualizan
  los espejos TS/Python.
- Lo que no está terminado sale apagado detrás de una opción.
- Las mediciones en QA las autoriza el equipo que administra las VM.
