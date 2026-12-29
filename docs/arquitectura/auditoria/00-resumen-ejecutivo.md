# 00 — Resumen ejecutivo

Auditoría de arquitectura de Integrity Radar sobre `origin/main` (`2ab0970`). Documentos: [01 inventario](01-inventario.md) ·
[02 arquitectura actual](02-arquitectura-actual.md) · [03 servicios](03-servicios.md) · [04 hallazgos](04-hallazgos.md) ·
[05 stack](05-stack.md) · [06 documentación](06-documentacion.md) · [07 objetivo](07-arquitectura-objetivo.md) ·
[08 plan](08-plan-migracion.md) · [09 preguntas](09-preguntas-abiertas.md) · [ADR propuestos](adr/).

## Diagnóstico

1. La base técnica es sólida: outbox, idempotencia, evidencias con hash, aislamiento por cliente con filtros globales y reglas
   de arquitectura ejecutadas como pruebas.
2. Los mayores riesgos no son técnicos sino de **cumplimiento**: cómo se obtienen los datos, cuánto se guardan y para qué.
3. La API ya está organizada por capacidad, pero sin fronteras ejecutables; el 39 % de los commits cruza componentes.
4. Lo que falta para crecer es **dominio**: no hay caso de revisión del analista ni especificación del modo light ni de la
   malla societaria.
5. La documentación principal (README de 1 584 líneas) contradice el código y la cobertura que se comunica.

## Cinco hallazgos principales

| ID | Severidad | Hallazgo |
| --- | --- | --- |
| HAL-001 | Crítico | Credenciales de un tercero versionadas en una migración aplicada (WP-02 sigue bloqueado por la rotación) |
| HAL-002 | Crítico | Técnicas de evasión anti-bot (navegador con cabeza, UA y huella TLS simulados, clave extraída de una página) sin revisión legal registrada |
| HAL-003 / HAL-004 | Crítico | Sin plazos de retención ni supresión por titular; la bitácora no registra la finalidad de cada consulta |
| HAL-005 | Crítico | Nombre y documento del sujeto en logs |
| HAL-006 | Crítico | La cobertura declarada (Chile, Argentina) no existe en el catálogo; cifras de fuentes contradictorias |

## Veredicto

- **Servicios:** mantener API (como **monolito modular**), worker .NET y portal; **retirar el worker Python** del despliegue
  hasta que la malla societaria demuestre necesitar resolución de entidades en Python (ADR propuesto 0007).
- **Stack:** .NET + Angular + SQL Server se mantienen; no hay motivo para cambiar de lenguaje. Python queda como puerta
  condicionada, no como default.
- **Arquitectura objetivo:** opción A (monolito modular con módulos Casos y Malla), con la ingesta preparada para separarse
  (opción B) si el volumen o Legal lo exigen.

## Tres primeras acciones

1. **Cerrar los críticos baratos esta semana:** rotar y retirar las credenciales (E1.1), sacar PII de los logs (E1.2),
   corregir la cobertura comunicada (E1.4).
2. **Red de seguridad:** guardia de `IgnoreQueryFilters` y pruebas de caracterización del pipeline (E0.2–E0.3); las pruebas
   de integración ya corren en CI (276 en verde).
3. **Llevar a Legal tres decisiones** con los ADR propuestos 0002 (acceso a fuentes), 0003 (retención) y 0004 (finalidad).

## Preguntas bloqueantes

P-04 revisión legal de las fuentes y técnicas anti-bot · P-09 plazos de retención (D-9) · P-10 rotación de credenciales ·
P-07 definición del modo light y si puede haber base compartida entre clientes · P-03 compromisos comerciales en Chile y
Argentina · P-14 origen de los nombres en fixtures.
