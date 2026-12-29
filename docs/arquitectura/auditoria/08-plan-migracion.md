# 08 — Plan de mejora y migración

Fase 7 de la auditoría. Plan incremental: cada paso se despliega y se revierte por separado, deja `main` funcionando y sigue
las reglas del repositorio (rama corta, PR pequeña con título convencional, funcionalidad inacabada apagada por
configuración, cambios de base de datos y contratos en modo *expand/contract*, prueba que falla antes de cada corrección).

Esfuerzo: S (≤ 2 días), M (≤ 1 semana), L (≤ 1 mes), XL (> 1 mes), para una persona. Los plazos de calendario suponen el
equipo actual de dos desarrolladores (`git shortlog` de 6 meses: 2 autores humanos) **[Inferencia]**; se recalculan cuando se
responda P-01.

## 1. Principios del plan

1. **Primero la red de seguridad, después los cambios de comportamiento.** Ningún paso que toque el pipeline de screening se
   fusiona sin las pruebas de caracterización de la fase 0.
2. **Riesgo antes que funcionalidad.** Los hallazgos críticos de seguridad y privacidad van primero; después, lo que
   desbloquea las funcionalidades nuevas (casos, modo light, malla societaria).
3. **Un cambio de cada tipo a la vez.** No se cambia de lenguaje y de arquitectura en el mismo paso; no se mueve código y se
   cambia su comportamiento en la misma PR.
4. **Las decisiones abiertas son puertas, no supuestos.** Un paso que depende de una decisión (D-n o P-nn) no empieza hasta
   que esté decidida; mientras, se avanza en lo que no depende de ella.
5. **Reutilizar el backlog existente.** Cuando un paso coincide con un WP de `docs/audit/backlog.md`, se ejecuta dentro de
   ese WP con la skill `fix-audit-finding`; los pasos nuevos se dan de alta como WP-33 en adelante.

## 2. Mapa del plan

```mermaid
flowchart LR
  subgraph F0["Fase 0 · Red de seguridad<br/>semanas 1-3"]
    E01["E0.1 Cobertura en CI"]
    E02["E0.2 Guardia de aislamiento"]
    E03["E0.3 Caracterización del pipeline"]
    E04["E0.4 Casos verificados"]
    E05["E0.5 Humo diario de fuentes"]
  end
  subgraph F1["Fase 1 · Críticos<br/>semanas 1-8"]
    E11["E1.1 Credenciales"]
    E12["E1.2 PII fuera de logs"]
    E13["E1.3 Fixtures sintéticos"]
    E14["E1.4 Cobertura real"]
    E15["E1.5 Política de acceso a fuentes"]
    E16["E1.6 Finalidad de consulta"]
    E17["E1.7 Guardia de Foundry"]
    E18["E1.8 Retención y supresión"]
  end
  subgraph F2["Fase 2 · Fronteras y plataforma<br/>semanas 4-14"]
    E21["E2.1 Reglas de módulos"]
    E22["E2.2 EF por módulo"]
    E23["E2.3 Monitoreo por interfaz"]
    E25["E2.5 TS vs OpenAPI"]
    E26["E2.6 Blobs deterministas"]
    E27["E2.7 Trazabilidad del productor"]
    E28["E2.8 Retiro worker Python"]
    E29["E2.9 Documentación"]
    E210["E2.10 Key Vault"]
    E212["E2.12 Camino a stg/prod"]
  end
  subgraph F3["Fase 3 · Casos y modo light<br/>semanas 10-22"]
    E31["E3.1 Especificaciones de dominio"]
    E32["E3.2 Módulo Casos"]
    E33["E3.3 Monitoreo contra Caso"]
    E34["E3.4 Identidad del sujeto"]
    E35["E3.5 Plan light"]
  end
  subgraph F4["Fase 4 · Malla societaria<br/>semanas 18+"]
    E41["E4.1 Especificación y fuentes"]
    E42["E4.2 Módulo Malla (FtM en .NET)"]
    E44["E4.4 Punto de decisión Python"]
  end
  subgraph F5["Fase 5 · IA gobernada<br/>continua"]
    E51["E5.1 Evaluación programada"]
    E52["E5.2 Activar Foundry"]
  end
  E03 --> E21
  E03 --> E16
  E02 --> E22
  E21 --> E22 --> E23
  E15 --> E28
  E15 --> E41
  E31 --> E32 --> E33
  E31 --> E35
  E34 --> E35
  E27 --> E32
  E04 --> E51 --> E52
  E17 --> E52
  E18 --> E35
  E31 --> E41 --> E42 --> E44
  E212 --> E35
```

## 3. Decisiones que desbloquean el plan

Detalle de cada pregunta en [09-preguntas-abiertas.md](09-preguntas-abiertas.md).

| Decisión | Quién decide **[Inferencia]** | Bloquea | Cuándo hace falta |
| --- | --- | --- | --- |
| P-04 Revisión legal de términos de uso y técnicas anti-bot (ADR propuesto 0002) | Legal / Riesgo de EY | E1.5 (c), E2.8, E4.1 | Semana 2 |
| P-09 / D-9 Plazos de retención y obligación de conservación de la firma | Legal + Calidad (Risk Management) | E1.8, E3.5 | Semana 4 |
| P-17 Catálogo de finalidades | Producto + Legal | E1.6 (paso obligatorio) | Semana 4 |
| P-10 Rotación de credenciales por el proveedor / reescritura de historial | Dueño de la relación con INDECOPI + Seguridad | E1.1 | Semana 1 |
| P-05 / D-11 Futuro del worker Python | Equipo + arquitectura | E2.8 | Semana 6 |
| P-07 Definición del modo light y base legal de la base compartida (ADR 0012 en pausa) | Producto + Legal | E3.5 | Semana 10 |
| P-12 Entornos stg/prod | Plataforma / DevOps | E2.12, salida a clientes reales | Semana 8 |
| P-06 Especificación de malla societaria | Producto | Fase 4 | Semana 16 |
| P-08 / D-8 Aprobación de Foundry y región | Privacidad + Seguridad | E5.2 | Cuando se quiera activar |
| P-01 Capacidades del equipo | Responsable del equipo | E4.4, recalcular plazos | Semana 2 |

## 4. Fases y pasos

Formato de cada paso: **objetivo · cambios · criterio de terminado · riesgo · esfuerzo · depende de · hallazgos · WP**.

### Fase 0 — Red de seguridad

Objetivo de la fase: poder cambiar el sistema sabiendo, con pruebas automáticas, que el resultado que recibe el cliente no
cambia sin querer.

#### E0.1 Cobertura visible en CI

- **Estado:** la mitad de verificación está **hecha durante la auditoría**: el CI ejecuta `Radar.IntegrationTests` con
  Testcontainers (276 aprobadas en la PR #212). Queda la parte de cobertura.
- **Objetivo:** que una caída de cobertura en módulos críticos se vea en la PR (HAL-023).
- **Cambios:** publicar el informe de `coverlet` en el resumen del job y fijar un umbral mínimo para aislamiento, outbox,
  ingesta y webhooks (sin filtros que excluyan pruebas de integración).
- **Terminado cuando:** el resumen de CI de una PR muestra la cobertura y una PR que la baja del umbral falla.
- **Riesgo:** bajo · **Esfuerzo:** S · **Depende de:** — · **Hallazgos:** HAL-023 · **WP:** amplía WP-04.

#### E0.2 Guardia de aislamiento entre clientes

- **Objetivo:** que ninguna consulta nueva pueda saltarse los filtros globales de cliente sin revisión (QS-1).
- **Cambios:** prueba de arquitectura que falla si un tipo fuera de una lista blanca usa `IgnoreQueryFilters` (hoy 60 usos en
  19 archivos; la lista blanca empieza con ellos y solo se reduce); prueba de integración generada desde las rutas
  `[TenantScoped]` que pide recursos de otro cliente y espera 404/403.
- **Terminado cuando:** ambas pruebas en verde en CI; una PR de prueba que añade un `IgnoreQueryFilters` falla.
- **Riesgo:** bajo · **Esfuerzo:** S–M · **Depende de:** E0.1 · **Hallazgos:** HAL-011 · **WP:** nuevo (WP-33).

#### E0.3 Pruebas de caracterización del pipeline de screening

- **Objetivo:** fijar el comportamiento actual de extremo a extremo: solicitud → plan de fuentes → mensajes → resultados →
  hallazgos → nivel de riesgo → webhook.
- **Cambios:** en `Radar.IntegrationTests`, escenarios con fuentes simuladas (respuestas grabadas) que aprueban la salida
  completa contra archivos de referencia (*snapshot*): sujeto persona con documento, persona sin documento, empresa,
  resultado parcial, fuente caída, reentrega del mismo `ResultId`. Se apoya en las pruebas de orquestación de WP-18.
- **Terminado cuando:** los seis escenarios corren en CI; cambiar un umbral de riesgo hace fallar al menos uno.
- **Riesgo:** medio (pruebas frágiles si se compara de más: normalizar fechas e IDs).
- **Esfuerzo:** M · **Depende de:** E0.1 · **Hallazgos:** red para HAL-008, HAL-013, HAL-016, HAL-018 · **WP:** nuevo.

#### E0.4 Conjunto de casos verificados

- **Objetivo:** medir la calidad de los resultados (no solo que el código no cambie) con casos cuyo resultado correcto ha
  confirmado un analista.
- **Cambios:** carpeta versionada con casos **sintéticos o anonimizados** (sujeto, fuentes esperadas, hallazgos esperados,
  nivel de riesgo esperado) construida a partir de las comparativas de QA del ADR 0015 y de
  `tests/Radar.UnitTests/Classification/FoundryEvalTests.cs`; script que ejecuta el conjunto contra un entorno y publica
  precisión y exhaustividad por fuente y categoría.
- **Terminado cuando:** ≥ 50 casos revisados por un analista; informe reproducible por comando; línea base registrada.
- **Riesgo:** medio (dependencia de tiempo de analistas; datos personales → usar sintéticos, ver E1.3).
- **Esfuerzo:** M · **Depende de:** E1.3 · **Hallazgos:** HAL-022, HAL-031 · **WP:** nuevo.

#### E0.5 Humo diario de fuentes activas

- **Objetivo:** detectar en ≤ 24 h que una fuente cambió su estructura (QS-7).
- **Cambios:** workflow programado (no bloqueante de PR) que consulta cada fuente activa con un sujeto de control conocido y
  compara la forma de la respuesta; alerta al canal del equipo.
- **Terminado cuando:** el job corre a diario en QA y un cambio simulado de una fuente genera alerta.
- **Riesgo:** bajo; cuidar la carga sobre las fuentes (una consulta por fuente y día).
- **Esfuerzo:** M · **Depende de:** E1.5 (solo fuentes con acceso aprobado) · **Hallazgos:** HAL-012 · **WP:** nuevo.

### Fase 1 — Hallazgos críticos

Empieza en paralelo con la fase 0: E1.1–E1.4 y E1.7 no tocan la lógica del pipeline. E1.5 (b), E1.6 y E1.8 esperan a E0.3.

#### E1.1 Credenciales de terceros fuera del repositorio

- **Objetivo:** que ninguna credencial de fuente viva en el código ni en migraciones (QS-12).
- **Cambios:** (1) rotación por el proveedor; (2) migración nueva que borra los valores de `radar.sources.settings`;
  (3) el scraper lee la credencial de configuración (variable de entorno hoy, Key Vault en E2.10); (4) Seguridad decide si se
  reescribe el historial.
- **Terminado cuando:** TruffleHog sin hallazgos en `HEAD`; la fuente funciona en QA con la credencial nueva inyectada;
  WP-02 cerrado.
- **Riesgo:** medio (la fuente puede quedar caída durante la rotación; coordinar ventana).
- **Esfuerzo:** S + dependencia externa · **Depende de:** P-10 · **Hallazgos:** HAL-001 · **WP:** WP-02.

#### E1.2 Datos personales fuera de los logs

- **Objetivo:** 0 nombres o documentos de sujetos en logs (QS-4).
- **Cambios:** sustituir en las plantillas de log el nombre y documento por identificadores técnicos (`searchId`, `resultId`,
  código de fuente); prueba que recorre las plantillas de log del ensamblado y falla si incluyen marcadores de sujeto.
- **Terminado cuando:** la prueba pasa; muestreo de logs de QA durante un screening sin PII.
- **Riesgo:** bajo (diagnóstico algo más difícil: correlacionar por `searchId`).
- **Esfuerzo:** S · **Depende de:** — · **Hallazgos:** HAL-005 · **WP:** nuevo (o ampliar WP-31).

#### E1.3 Fixtures con datos sintéticos

- **Objetivo:** que el repositorio no contenga antecedentes de personas reales.
- **Cambios:** confirmar el origen de los nombres de `foundry-v1-cases.json` y `calidad.html` (P-14); si son reales,
  sustituirlos por sintéticos y valorar con Seguridad la limpieza del historial.
- **Terminado cuando:** confirmación escrita del origen o PR de sustitución fusionada.
- **Riesgo:** bajo · **Esfuerzo:** S · **Depende de:** P-14 · **Hallazgos:** HAL-031 · **WP:** nuevo.

#### E1.4 Cobertura comunicada = cobertura implementada

- **Objetivo:** que ningún documento ni material comercial prometa fuentes o países que el catálogo no tiene.
- **Cambios:** (1) informe de cobertura por país generado desde el catálogo activo (`GET /api/v1/sources` o consulta sobre
  migraciones) y publicado en `docs/referencia/`; (2) corregir README y documentos que citan cifras distintas; (3) informar a
  producto de que Chile y Argentina solo tienen medios adversos (P-03).
- **Terminado cuando:** una sola cifra de fuentes activas en toda la documentación, enlazada al informe generado.
- **Riesgo:** bajo técnico; alto comercial si hay compromisos firmados → escalar.
- **Esfuerzo:** S (doc) / M (informe generado) · **Depende de:** P-03 · **Hallazgos:** HAL-006, HAL-025 · **WP:** nuevo.

#### E1.5 Política de acceso a fuentes

- **Objetivo:** 100 % de fuentes activas con base legal y método de acceso aprobado (QS-5); ADR propuesto 0002.
- **Cambios en tres PR:**
  - (a) Quitar el extra `ddddocr` de `workers/python/pyproject.toml` (S, sin dependencia).
  - (b) Migración aditiva: registro de acceso por fuente (método, URL de términos, fecha de revisión, aprobador); validación
    en `SourceSettingsRules` que impide activar una fuente sin registro aprobado, **apagada por configuración** hasta (c).
  - (c) Revisión legal fuente por fuente; desactivar por migración las que no se aprueben; encender la validación.
- **Terminado cuando:** validación encendida en QA; informe de cobertura (E1.4) refleja las fuentes aprobadas.
- **Riesgo:** alto de negocio (pérdida de cobertura) → comunicar antes de (c).
- **Esfuerzo:** M + decisión legal · **Depende de:** P-04, E0.3 · **Hallazgos:** HAL-002 · **WP:** nuevo.

#### E1.6 Finalidad de cada consulta

- **Objetivo:** 100 % de consultas con quién, cuándo, sobre quién y para qué (QS-6); ADR propuesto 0004.
- **Cambios (expand/contract):** (1) campo opcional `purpose` + `purposeReference` en la solicitud, en BD y en los espejos TS
  y Python; valor por defecto configurable por aplicación; (2) el portal lo pide; el monitoreo lo hereda del alta del
  proveedor; (3) tras aviso a integradores, obligatorio y columna `NOT NULL`.
- **Terminado cuando:** el paso (3) en QA; la prueba de contrato OpenAPI (WP-10) acepta el cambio como compatible en (1).
- **Riesgo:** medio (integradores externos) · **Esfuerzo:** M · **Depende de:** P-17, E0.3 · **Hallazgos:** HAL-004 ·
  **WP:** nuevo (relacionado con SEC-007 de WP-31).

#### E1.7 Guardia de activación de Foundry

- **Objetivo:** que Foundry no pueda activarse sin aprobación registrada y con datos mínimos.
- **Cambios:** quitar el documento de identidad de la carga enviada; validación de arranque que exige un identificador de
  aprobación junto con `IsEnabled`; registrar región y despliegue en el arranque.
- **Terminado cuando:** prueba de opciones: `IsEnabled=true` sin aprobación falla al arrancar.
- **Riesgo:** bajo (hoy está apagado) · **Esfuerzo:** S · **Depende de:** — · **Hallazgos:** HAL-007 · **WP:** WP-31.

#### E1.8 Retención y supresión

- **Objetivo:** plazos de conservación aplicados y supresión por titular en ≤ 15 días hábiles (QS-3); ADR propuesto 0003.
- **Cambios en tres PR:** (1) opciones de retención por clase de dato + marca de conservación legal (migración aditiva),
  sin purga activa; (2) purga en lotes en `MaintenanceService`, incluida Blob, apagada por defecto; (3) operación de
  supresión por `subject_key` y cliente, con bitácora; encender en QA.
- **Terminado cuando:** prueba de integración que crea datos antiguos y verifica su purga y la supresión con constancia.
- **Riesgo:** alto (borrado irreversible) → modo «simulación» que solo cuenta antes de borrar; copia de seguridad verificada.
- **Esfuerzo:** L · **Depende de:** P-09 (D-9), E0.3, E2.6 · **Hallazgos:** HAL-003 · **WP:** WP-31.

#### Limpieza rápida (una PR)

Eliminar `.split-tmp.ps1` (HAL-028); restringir métodos y cabeceras CORS a los usados (HAL-026); documentar que el límite de
tasa es por instancia (HAL-027); corregir el hueco de ADR 0009 y los totales del backlog (HAL-029). Esfuerzo S.

### Fase 2 — Fronteras de módulo y plataforma

Objetivo de la fase: que los módulos nuevos (Casos, Malla) puedan añadirse sin aumentar el acoplamiento, y que la plataforma
esté lista para clientes reales.

#### E2.1 Reglas de módulos ejecutables

- **Objetivo:** aceptar el ADR propuesto 0001 y hacerlo cumplir.
- **Cambios:** pruebas ArchUnit: un módulo solo usa la interfaz pública de otro; los controladores no usan `RadarDbContext`.
  Lista de excepciones inicial con el estado actual (patrón `FileLayoutKnown.txt`), que solo se reduce.
- **Terminado cuando:** reglas en verde con la lista de excepciones; documentada en `docs/arquitectura/`.
- **Riesgo:** bajo · **Esfuerzo:** S · **Depende de:** E0.3 · **Hallazgos:** HAL-013 · **WP:** nuevo.

#### E2.2 Configuración EF por módulo

- **Objetivo:** que cada módulo sea dueño de su mapeo y sus tablas.
- **Cambios:** mover la configuración de `RadarDbContext.OnModelCreating` a `IEntityTypeConfiguration<T>` en la carpeta de
  cada módulo; sin cambios de esquema (la migración generada debe ser vacía).
- **Terminado cuando:** caracterización (E0.3) y aislamiento (E0.2) en verde; `RadarDbContext` sin configuración de entidades.
- **Riesgo:** medio (filtros globales mal movidos → lo detecta E0.2) · **Esfuerzo:** M · **Depende de:** E2.1, E0.2 ·
  **Hallazgos:** HAL-013 · **WP:** nuevo (relacionado con CODE-009 de WP-30).

#### E2.3 Monitoreo por interfaces públicas

- **Objetivo:** retirar las excepciones de Monitoreo → Screening/Proveedores de la lista de E2.1.
- **Cambios:** interfaces públicas mínimas en Screening («lanzar screening», «último resultado») y Proveedores («cartera»);
  Monitoreo solo las usa. Sin cambio de comportamiento.
- **Terminado cuando:** lista de excepciones de E2.1 sin entradas de Monitoreo; pruebas de monitoreo en verde.
- **Riesgo:** medio · **Esfuerzo:** M · **Depende de:** E2.1 · **Hallazgos:** HAL-013 · **WP:** nuevo.

#### E2.4 Consultas fuera de los controladores

Mover las consultas EF de controladores a servicios del módulo cuando se toquen (regla de E2.1 con excepciones). S por
controlador · HAL-021.

#### E2.5 Tipos del portal verificados contra OpenAPI

- **Objetivo:** que un cambio de API que rompa el portal falle en CI.
- **Cambios:** generar los tipos TS desde el OpenAPI versionado (WP-19) o comprobar en CI que `radar.models.ts` es compatible
  con él.
- **Terminado cuando:** cambiar un campo en un DTO sin actualizar el portal hace fallar CI.
- **Riesgo:** bajo · **Esfuerzo:** M · **Depende de:** — · **Hallazgos:** HAL-014 · **WP:** amplía WP-10.

#### E2.6 Evidencias sin duplicados ni huérfanas

- **Objetivo:** reentregas sin blobs duplicados (QS-9).
- **Cambios:** ruta de blob determinista por `ResultId` (sobrescribe); barrido de huérfanos en `MaintenanceService`, apagado
  por defecto.
- **Terminado cuando:** prueba de reentrega del mismo `ResultId` deja un único blob; el barrido en QA informa 0 huérfanos
  nuevos.
- **Riesgo:** bajo · **Esfuerzo:** S · **Depende de:** E0.3 · **Hallazgos:** HAL-016 · **WP:** nuevo.

#### E2.7 Trazabilidad del productor

- **Objetivo:** reproducir cómo se produjo cada hallazgo (QS-2).
- **Cambios (expand):** `producer_version`, `model_deployment` y `prompt_sha256` en el mensaje de resultado (`SchemaVersion`
  2, compatible), columnas nullable en `findings`, espejos TS/Python y JSON Schema.
- **Terminado cuando:** los hallazgos nuevos en QA llevan los tres campos; un consumidor v1 sigue funcionando.
- **Riesgo:** bajo · **Esfuerzo:** M · **Depende de:** E0.3 · **Hallazgos:** HAL-008 · **WP:** nuevo.

#### E2.8 Retiro del worker Python

- **Objetivo:** eliminar el coste de una segunda toolchain sin valor en producción (ADR propuesto 0007).
- **Cambios:** quitar el perfil `Python` del despliegue, CI/CD e imagen; conservar contratos y JSON Schema; portar INTERPOL a
  .NET solo si su acceso se aprueba en E1.5.
- **Terminado cuando:** CI/CD sin pasos Python; ninguna fuente activa con perfil `Python`.
- **Riesgo:** bajo (INTERPOL ya está desactivada) · **Esfuerzo:** S · **Depende de:** P-05/D-11, E1.5 ·
  **Hallazgos:** HAL-017, HAL-030 · **WP:** WP-08/WP-09 (D-11).

#### E2.9 Reestructuración documental

Serie de PR de solo documentación según [06-documentacion.md](06-documentacion.md) y ADR propuesto 0008: dividir el README,
crear `docs/dominio/`, índice de ADR, `AGENTS.md` como puntero, mover lo obsoleto a `docs/historico/`. M · HAL-015, HAL-025,
HAL-029.

#### E2.10 Secretos en Key Vault

Key Vault + identidad administrada para secretos de fuentes y webhooks; la rotación no requiere desplegar (QS-12). M ·
HAL-019 · depende de P-02.

#### E2.11 Kafka con TLS/SASL

Confirmar la topología de QA (P-15); si los brokers no están aislados, TLS/SASL mediante cambio en el chassis. L · HAL-020 ·
WP-11.

#### E2.12 Camino de promoción a stg/prod

- **Objetivo:** que la primera versión para clientes reales salga por un camino repetible (QS-8, QS-9 medidos en stg).
- **Cambios:** entornos stg y prod con aprobación manual en `cd.yml`, secretos por entorno, copia de seguridad y restauración
  probadas, runbook de incidentes.
- **Terminado cuando:** una versión promovida de QA a stg con el mismo artefacto y una restauración probada.
- **Riesgo:** medio · **Esfuerzo:** L · **Depende de:** P-12, E2.10 · **Hallazgos:** HAL-024 · **WP:** nuevo.

### Fase 3 — Casos de revisión y modo light

Objetivo de la fase: que Radar soporte la conclusión del analista y el modo light sobre una base sana.

#### E3.1 Especificaciones de dominio

- **Objetivo:** describir antes de construir (HAL-010).
- **Cambios:** `docs/dominio/` con sujeto e identidad, caso y disposición, plan light vs due diligence, finalidad, retención;
  vocabulario en `docs/glossary.md`.
- **Terminado cuando:** revisado y aprobado por producto y por un analista de Integrity.
- **Riesgo:** bajo · **Esfuerzo:** M · **Depende de:** P-07 · **Hallazgos:** HAL-010.

#### E3.2 Módulo Casos y evidencia

- **Objetivo:** registrar la conclusión del analista por hallazgo (ADR propuesto 0005).
- **Cambios en PR sucesivas:** tablas `cases`, `case_findings`, `dispositions` (aditivas) → servicio y endpoints
  `/api/v1/cases` apagados por configuración → informe emitido desde el Caso → pantallas del portal → encendido en QA.
- **Terminado cuando:** un analista abre un caso desde un screening, dispone cada hallazgo y emite el informe en QA.
- **Riesgo:** medio · **Esfuerzo:** L (API) + L (portal) · **Depende de:** E3.1, E2.1, E2.7, E1.6 · **Hallazgos:** HAL-009.

#### E3.3 Monitoreo contra el último Caso

Monitoreo notifica solo hallazgos nuevos sin disposición. M · depende de E3.2, E2.3 · HAL-009.

#### E3.4 Identidad del sujeto y homónimos

- **Objetivo:** no mezclar homónimos (HAL-018).
- **Cambios:** distinguir identidad fuerte (documento válido) de débil (solo nombre) en el sujeto; los sujetos débiles no se
  reutilizan entre búsquedas ni entran en la base compartida; mostrarlo en el portal.
- **Terminado cuando:** prueba de dos homónimos sin documento en el mismo cliente → dos sujetos distintos o reutilización
  desactivada.
- **Riesgo:** medio (cambia la reutilización: cubrir con E0.3) · **Esfuerzo:** M · **Depende de:** E0.3, E3.1.

#### E3.5 Plan light

- **Objetivo:** screening light p95 ≤ 5 s (QS-8) sin un segundo flujo (ADR propuesto 0006).
- **Cambios:** (1) plan «light» en `SearchPlanner` que usa solo resultados vigentes reutilizables **del mismo cliente** (ADR
  0012 fase 3, ya en marcha); (2) si Legal lo aprueba, esquema `radar_shared` sin columna de cliente, alimentado por descargas
  completas de listas y por resultados de sujetos con identidad fuerte; regla ArchUnit: Ingesta no lee tablas de cliente.
- **Terminado cuando:** (1) en QA con métrica de latencia; (2) solo tras aprobación legal.
- **Riesgo:** alto si se comparte entre clientes sin base legal → puerta P-07 · **Esfuerzo:** M (1) + L (2) ·
  **Depende de:** E3.1, E3.4, E1.8, E2.12 · **Hallazgos:** HAL-010, HAL-018.

### Fase 4 — Malla societaria

#### E4.1 Especificación y fuentes de registros mercantiles

Especificación funcional (qué relaciones, qué profundidad, beneficiario final, cómo se presenta) y selección de fuentes con
registro de acceso aprobado (E1.5). M · depende de P-06, E1.5, E3.1 · HAL-010.

#### E4.2 Módulo Malla con formato FollowTheMoney en .NET

Tablas de entidades y relaciones con esquema FtM, ingesta desde las fuentes de E4.1, `GET /api/v1/subjects/{id}/network`,
apagado por configuración. L · depende de E4.1, E2.1.

#### E4.3 Screening de entidades relacionadas

Las entidades de la malla se someten a screening normal con origen `Network`; los resultados se agregan al Caso. M · depende de
E4.2, E3.2.

#### E4.4 Punto de decisión: servicio Python de resolución de entidades

Evaluar los criterios del ADR propuesto 0007 con datos reales de E4.2 (tasa de duplicados entre fuentes, volumen, necesidad de
juicios humanos) y P-01. Si se cumplen: servicio Python de ingesta/resolución (FtM + `nomenklatura`) detrás de Kafka, sin
acceso a SQL del núcleo (XL). Si no: seguir en .NET. **No se cambia de lenguaje y de arquitectura a la vez**: el servicio se
introduce solo cuando el módulo Malla ya funciona en .NET.

### Fase 5 — IA gobernada (continua)

- **E5.1 Evaluación programada** (S): job manual/programado que ejecuta el conjunto de E0.4 contra el clasificador y falla
  bajo el umbral por categoría (QS-11). HAL-022.
- **E5.2 Activar Foundry** (S + decisión): solo con D-8 aprobada, la guardia de E1.7, la evaluación de E5.1 por encima del
  umbral y la trazabilidad de E2.7. HAL-007, WP-31.

## 5. Horizonte

| Horizonte | Pasos | Resultado visible |
| --- | --- | --- |
| **30 días** | E0.1, E0.2, E0.3, E1.1, E1.2, E1.3, E1.4, E1.5 (a), E1.7, limpieza rápida; ADR propuestos 0001, 0002, 0007, 0008 discutidos | Sin secretos ni PII en logs; cobertura honesta; red de pruebas del pipeline |
| **90 días** | E0.4, E0.5, E1.5 (b, c), E1.6, E1.8, E2.1–E2.3, E2.5–E2.9, E3.1 | Críticos cerrados; fronteras ejecutables; trazabilidad; documentación ordenada; un lenguaje en producción |
| **6 meses** | E2.10–E2.12, E3.2–E3.5, E4.1, E5.1 | Casos y modo light en QA; listo para stg/prod |
| **> 6 meses** | E4.2–E4.4, E5.2 | Malla societaria; decisión informada sobre Python; IA activada con aprobación |

## 6. Trazabilidad hallazgo → paso

| Hallazgo | Paso | Hallazgo | Paso | Hallazgo | Paso |
| --- | --- | --- | --- | --- | --- |
| HAL-001 | E1.1 | HAL-012 | E0.5 | HAL-023 | E0.1 |
| HAL-002 | E1.5 | HAL-013 | E2.1–E2.3 | HAL-024 | E2.12 |
| HAL-003 | E1.8 | HAL-014 | E2.5 | HAL-025 | E1.4, E2.9 |
| HAL-004 | E1.6 | HAL-015 | E2.9 | HAL-026 | Limpieza rápida |
| HAL-005 | E1.2 | HAL-016 | E2.6 | HAL-027 | Limpieza rápida |
| HAL-006 | E1.4 | HAL-017 | E2.8 | HAL-028 | Limpieza rápida |
| HAL-007 | E1.7, E5.2 | HAL-018 | E3.4 | HAL-029 | Limpieza rápida, E2.9 |
| HAL-008 | E2.7 | HAL-019 | E2.10 | HAL-030 | E2.8 |
| HAL-009 | E3.2, E3.3 | HAL-020 | E2.11 | HAL-031 | E1.3 |
| HAL-010 | E3.1, E3.5, E4.1 | HAL-021 | E2.4 | | |
| HAL-011 | E0.2 | HAL-022 | E0.4, E5.1 | | |

## 7. Indicadores de avance

| Indicador | Línea base (hoy) | Meta | Escenario |
| --- | --- | --- | --- |
| Secretos en `HEAD` y migraciones | 1 conjunto (HAL-001) | 0 | QS-12 |
| Plantillas de log con datos del sujeto | > 0 (HAL-005) | 0 | QS-4 |
| Fuentes activas con registro de acceso aprobado | 0 % | 100 % | QS-5 |
| Consultas con finalidad registrada | 0 % | 100 % | QS-6 |
| Usos de `IgnoreQueryFilters` fuera de lista blanca | sin control (60 usos) | 0; lista blanca decreciente | QS-1 |
| Excepciones a reglas de módulo | se mide en E2.1 | decreciente cada mes | — |
| Tiempo de detección de fuente rota | sin medir (lo reporta el cliente) | ≤ 24 h | QS-7 |
| Hallazgos con versión de productor/modelo/prompt | 0 % | 100 % de los nuevos | QS-2 |
| Precisión por categoría en el conjunto verificado | sin línea base | ≥ umbral acordado | QS-11 |
| Commits que cruzan componentes | 39,2 % (último semestre) | tendencia a la baja | — |

## 8. Qué no hacer

- **Big bang.** Nada de reescribir la API, el worker o el portal; nada de una rama larga «v2».
- **Mover código sin pruebas.** E2.x espera a E0.2 y E0.3; cada PR de movimiento no cambia comportamiento.
- **Cambiar de lenguaje y de arquitectura a la vez.** La malla se construye primero en .NET; Python solo entra tras E4.4.
- **Microservicios por capacidad.** El coste de operación y las transacciones distribuidas no compensan con dos personas.
- **Activar la base compartida o Foundry antes de la decisión legal.** Las puertas P-07 y P-08 no se saltan con un *flag*.
- **Resolver captchas o reforzar la evasión anti-bot para recuperar cobertura.** Si una fuente no se puede consultar de forma
  aprobada, se desactiva y se comunica.
- **Editar migraciones aplicadas** (incluida la de HAL-001): siempre una migración nueva.
- **Debilitar reglas de arquitectura** para que pase una PR: se añade la excepción explícita y se planifica su retirada.

## 9. Gobierno del plan

- Cada paso nuevo se da de alta en `docs/audit/backlog.md` como WP con su hallazgo HAL y su criterio de terminado.
- Revisión quincenal de 30 minutos: estado de pasos, decisiones pendientes (tabla de la sección 3) e indicadores.
- Al aceptar un ADR propuesto, se renumera desde 0016 en `docs/adr/` y se enlaza desde aquí.
- Este documento se actualiza al cerrar cada fase; los hallazgos cerrados se marcan en [04-hallazgos.md](04-hallazgos.md).
