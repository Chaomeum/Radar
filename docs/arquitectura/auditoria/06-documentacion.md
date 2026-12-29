# 06 — Documentación

Fase 5. Inventario de los `.md` versionados (sin contar esta auditoría), clasificación Diátaxis, problemas y estructura
objetivo. **Ninguna acción se ejecuta en este PR.**

Comando del inventario: `git ls-files "*.md"`, tamaño en bytes y `git log -1 --format=%ad --date=short -- <archivo>` **[Hecho]**.

## 1. Inventario y clasificación

Tipos: **T** tutorial · **G** guía práctica · **R** referencia · **E** explicación · **ADR** · **Dom** especificación de dominio
· **Ag** instrucciones para agentes · **Ruido** (sin valor vigente).

| Archivo | Bytes | Última modificación | Propósito real | Tipo |
| --- | --- | --- | --- | --- |
| `README.md` | 138 160 | 2026-12-16 | Manual completo: qué es, instalación, API, fuentes, portal, despliegue, ADR, segunda etapa | T + G + R + E mezclados |
| `CHANGELOG.md` | 97 784 | 2026-12-16 | Registro de cambios | R |
| `PRODUCT.md` | 3 612 | 2026-12-10 | Visión y alcance del producto | E |
| `.github/copilot-instructions.md` | 6 099 | 2026-12-04 | Reglas para agentes | Ag |
| `.github/instructions/*.instructions.md` (5) | 618–1 671 | 2026-12-04/06 | Reglas por área | Ag |
| `.github/skills/*/SKILL.md` (2) | 3 710 / 4 509 | 2026-12-04/08 | Procedimientos para agentes | Ag |
| `.github/pull_request_template.md` | 1 494 | 2026-12-04 | Plantilla de PR | R |
| `docs/adr/0001…0008, 0010…0015` (14) | 706–21 654 | 2026-12-04…14 | Decisiones | ADR |
| `docs/arquitectura/README.md` | 8 674 | 2026-12-16 | Visión técnica, C4 L1/L2 | E |
| `docs/arquitectura/busqueda.md` | 18 699 | 2026-12-16 | Búsqueda y relevancia | E |
| `docs/arquitectura/extensibilidad-e-ia.md` | 14 169 | 2026-12-16 | Extensión de fuentes e IA | E |
| `docs/arquitectura/seguridad-e-integraciones.md` | 13 991 | 2026-12-16 | Seguridad e integraciones | E |
| `docs/audit/README.md` | 3 015 | 2026-12-04 | Índice de la auditoría técnica | R |
| `docs/audit/00-inventory.md` | 15 641 | 2026-12-04 | Inventario del 2026-12-04 | R (desactualizado) |
| `docs/audit/{API,ARCH,CODE,PERF,SEC,UX}-report.md` (6) | 31 892–56 483 | 2026-12-04/16 | Informes por área | E (histórico) |
| `docs/audit/99-consolidated-report.md` | 78 132 | 2026-12-16 | Informe consolidado | E (histórico) |
| `docs/audit/backlog.md` | 15 548 | 2026-12-10 | Backlog WP-00…WP-32 y decisiones D-n | R (vivo) |
| `docs/design/portal-v2/notas.md` | 5 981 | 2026-12-10 | Propuesta de interfaz | E |
| `docs/design/power-bi/README.md` | 7 023 | 2026-12-06 | Maquetas Power BI | R |
| `docs/design/power-bi/puesta-en-marcha.md` | 17 583 | 2026-12-06 | Cómo publicar los tableros | G |
| `docs/glossary.md` | 2 474 | 2026-12-04 | Glosario y política de idioma | R / Dom |
| `docs/observability.md` | 3 980 | 2026-12-04 | Métricas y trazas del pipeline | R |
| `docs/performance.md` | 20 812 | 2026-12-10 | Rendimiento y capacidad (WP-29) | E + R |
| `docs/radar-anterior-vs-nuevo.md` | 4 449 | 2026-12-03 | Comparación con el sistema anterior | E (histórico) |
| `docs/runbooks/correo-entregabilidad.md` | 9 147 | 2026-12-07 | Runbook de correo | G |
| `docs/runbooks/webhook-secret-rotation.md` | 1 602 | 2026-12-04 | Runbook de rotación | G |
| `docs/sources-coverage.md` | 9 620 | 2026-12-06 | Estado de cobertura de fuentes | R (desactualizado) |
| `docs/ui-kit.md` | 4 440 | 2026-12-05 | Kit de UI | R |
| `workers/python/README.md` | 3 893 | 2026-12-04 | Worker Python | G + R |

No hay `.md` de ruido puro ni READMEs que solo repitan el nombre de la carpeta **[Hecho]**.

## 2. Problemas detectados

### 2.1 README monolítico

`README.md` tiene 1 584 líneas y 27 secciones de nivel 2 que mezclan los cuatro tipos Diátaxis (p. ej. instalación en
`README.md:175`, referencia de endpoints en `:394-546`, guía «Agregar una fuente» en `:1018-1049`, ADR en `:1509`) **[Hecho]**. Consecuencias:
contradicciones internas (2.3) y difícil lectura para personas y agentes.

### 2.2 Duplicados

| Tema | Dónde | Evidencia |
| --- | --- | --- |
| Catálogo y estado de fuentes | `README.md` (sección «Fuentes» `:28-83` y notas `:700-716`), `docs/sources-coverage.md`, `docs/radar-anterior-vs-nuevo.md`, `docs/audit/00-inventory.md`, ADR 0014 | **[Hecho]** |
| Arquitectura C4 | `README.md:83-160` (sección «Arquitectura»), `docs/arquitectura/README.md` | **[Hecho]** |
| Índice de ADR | `README.md:1509-1518` (incompleto) y la carpeta `docs/adr/` | **[Hecho]** |
| Reglas de idioma | `.github/copilot-instructions.md` («Language»), `docs/glossary.md` | **[Hecho]**; coherentes entre sí |

### 2.3 Contradicciones y documentos desactualizados

| # | Afirmación | Contradicción | Evidencia |
| --- | --- | --- | --- |
| C-1 | «Hay ocho fuentes activas… Todavía no hay portal: todo se prueba desde Swagger» | El portal existe y el propio README lo describe; hay decenas de fuentes activadas | `README.md:12-13` frente a `web/`, `README.md:1123` y migraciones `V20261216000100/200/300` **[Hecho]** |
| C-2 | «Segunda etapa: pruebas de integración con Testcontainers» | Ya existen | `README.md:1522` frente a `tests/Radar.IntegrationTests/Infrastructure/RadarFixture.cs` **[Hecho]** |
| C-3 | Número de fuentes: 8, 25, 27 de 64, 30, 40, 64, 75, 82 | Cifras distintas según el documento | `README.md:12,1123`; `docs/sources-coverage.md:11`; `docs/radar-anterior-vs-nuevo.md:22,39`; `docs/audit/00-inventory.md:81`; `docs/adr/0014-direcciones-de-las-fuentes.md:11`; 64 registros en `ServiceCollectionExtensions.cs:65-158` **[Hecho]** |
| C-4 | GACETAPA se consulta con Chromium | El mismo archivo dice que exige hCaptcha real | `docs/sources-coverage.md:40` frente a `:54` **[Hecho]** |
| C-5 | `docs/audit/00-inventory.md`: 16 migraciones, README de 825 líneas, INTERPOL activa, sin instrucciones de agentes | Hoy: 53 migraciones, 1 584 líneas, INTERPOL desactivada, instrucciones en `.github/` | **[Hecho]** |
| C-6 | Índice de ADR del README termina en 0008 | Existen 0010–0015; 0009 no existe | `README.md:1509-1518`; `docs/adr/` **[Hecho]** |
| C-7 | `docs/audit/backlog.md` resume «26 Done, 7 Blocked» | La tabla de WP no da esos totales | **[Hecho]** |
| C-8 | El producto declara cobertura de Chile y Argentina | No hay fuentes CL/AR en el catálogo (HAL-006) | **[Hecho]** |
| C-9 | ADR 0010 sigue en estado «Propuesta» | Sin evidencia de aceptación ni rechazo | `docs/adr/0010-tableros-power-bi.md:3` **[Hecho]** |

### 2.4 Idioma

`docs/audit/*.md` y `docs/glossary.md` están en inglés, mientras la regla del repositorio pide documentación en español
(`.github/copilot-instructions.md`, sección «Conventions») **[Hecho]**. La auditoría previa es histórica; traducirla no
aporta valor: basta con marcarla como archivo **[Inferencia]**.

### 2.5 Instrucciones para agentes

Concentradas y coherentes: `.github/copilot-instructions.md` + 5 archivos por área con `applyTo` + 2 skills **[Hecho]**. No hay
conflictos entre ellas. Falta `AGENTS.md` para agentes distintos de Copilot (Codex, Claude); debería ser un puntero a
`.github/copilot-instructions.md`, no una copia.

### 2.6 Especificaciones de dominio ausentes

No existen `docs/dominio/` ni especificaciones de modo light, malla societaria, caso/revisión ni política de fuentes
(HAL-009, HAL-010) **[Hecho]**.

## 3. Estructura objetivo mínima

```text
README.md                    qué es, cómo levantarlo (radar.ps1), dónde está el resto  (≤ 150 líneas)
AGENTS.md                    puntero a .github/copilot-instructions.md
CHANGELOG.md
docs/
├── producto/                visión, alcance, cobertura por país (generada desde el catálogo)   ← PRODUCT.md
├── arquitectura/            C4, escenarios de calidad, búsqueda, seguridad, extensibilidad e IA
│   └── auditoria/           esta auditoría
├── adr/                     registro de decisiones (índice propio en docs/adr/README.md)
├── dominio/                 glosario, sujeto/fuente/hallazgo/caso, modo light, malla-societaria.md, política de fuentes
├── guias/                   instalar, añadir una fuente, API para integradores, portal
├── referencia/              API v1, configuración, mensajes Kafka, catálogo de fuentes
├── operacion/               runbooks, observabilidad, rendimiento, despliegue
└── historico/               auditoría 2026-12, radar-anterior-vs-nuevo
.github/                     copilot-instructions.md, instructions/, skills/
```

## 4. Acciones por archivo (propuestas, no ejecutadas)

| Archivo | Acción | Motivo |
| --- | --- | --- |
| `README.md` | **Dividir**: conservar ≤ 150 líneas; mover secciones a `docs/guias/`, `docs/referencia/`, `docs/operacion/` | C-1, C-2, C-6; mezcla Diátaxis |
| `README.md` § «Registro de decisiones» | **Mover a** `docs/adr/README.md` y completar 0010–0015 | C-6 |
| `README.md` § «Segunda etapa» | **Eliminar** tras mover PJ y despliegue stg/prod al backlog | C-2 |
| `PRODUCT.md` | **Mover a** `docs/producto/vision.md` y corregir cobertura | C-8 |
| `CHANGELOG.md` | Conservar | Registro vivo |
| `.github/**` | Conservar | Coherente |
| `AGENTS.md` (nuevo) | Crear como puntero | 2.5 |
| `docs/adr/*` | Conservar; decidir estado de 0010; anotar el hueco 0009 | C-9 |
| `docs/arquitectura/*.md` | Conservar | Recientes y de calidad |
| `docs/audit/backlog.md` | Conservar hasta cerrar WP; corregir totales | C-7 |
| `docs/audit/` (resto) | **Mover a** `docs/historico/auditoria-2026-12/` | Histórico; C-5 |
| `docs/sources-coverage.md` | **Fusionar con** `docs/referencia/fuentes.md` generado desde el catálogo | C-3, C-4 |
| `docs/radar-anterior-vs-nuevo.md` | **Mover a** `docs/historico/` | Comparación de una etapa cerrada |
| `docs/glossary.md` | **Mover a** `docs/dominio/glosario.md` (y traducir) | Es dominio; idioma |
| `docs/observability.md`, `docs/performance.md` | **Mover a** `docs/operacion/` | Operación |
| `docs/runbooks/*` | **Mover a** `docs/operacion/runbooks/` | Operación |
| `docs/design/**`, `docs/ui-kit.md` | Conservar en `docs/design/` | Diseño de UI |
| `workers/python/README.md` | Conservar mientras exista el worker (HAL-017) | — |
