# 09 — Preguntas abiertas y supuestos

La auditoría se ejecutó en modo asíncrono: no se detuvo a preguntar. Lo que no se pudo verificar en el repositorio está aquí,
con la decisión que bloquea y el supuesto que se usó mientras tanto. Las preguntas marcadas **Bloqueante** impiden empezar al
menos un paso del [plan](08-plan-migracion.md).

## 1. Preguntas

| ID | Pregunta | Por qué importa / evidencia | Bloquea | Supuesto usado | Prioridad |
| --- | --- | --- | --- | --- | --- |
| P-01 | ¿Qué experiencia real tiene el equipo en .NET, Angular y Python, y cuántas personas habrá en los próximos 12 meses? | Las notas de «conocimiento» de la matriz de [05](05-stack.md) dependen de ello; el historial muestra 2 autores humanos en 6 meses | Plazos del plan; E4.4 (Python sí/no) | Equipo de 2 personas, fuerte en .NET/Angular, Python ocasional | Alta |
| P-02 | ¿Qué restricciones corporativas de EY aplican (lenguajes, imágenes base, regiones Azure, servicios PaaS aprobados como Key Vault, AI Search, Service Bus)? | No hay documento en el repositorio | E2.10, E2.12, opción «AI Search» de [05](05-stack.md) | Azure con Key Vault y SQL Server permitidos | Alta |
| P-03 | ¿Se ha prometido a algún cliente cobertura de fuentes oficiales de Chile o Argentina? | El catálogo no tiene fuentes con país CL/AR; solo ediciones de medios adversos (`NewsEdition.cs:24`) — HAL-006 | E1.4 (comunicación) | No hay compromiso firmado | **Bloqueante** (comercial) |
| P-04 | ¿Ha revisado Legal / Riesgo los términos de uso de cada fuente y la aceptabilidad de navegador con cabeza bajo Xvfb, User-Agent simulado, huella TLS de Chrome y claves extraídas de páginas? ¿Y la consulta a PJ/CEJ con Radware + captcha (`README.md:1520-1527`)? | HAL-002; ADR propuesto 0002 | E1.5 (c), E2.8, E4.1 | No hay revisión registrada | **Bloqueante** |
| P-05 | ¿Se mantiene el worker Python (D-11)? ¿Hay planes de fuentes que solo puedan hacerse en Python? | HAL-017; INTERPOL desactivada (D-1) | E2.8 | Se retira hasta E4.4 | Media |
| P-06 | ¿Existe especificación funcional de la malla societaria (profundidad, beneficiario final, fuentes, presentación)? ¿Se confirma FollowTheMoney como formato? | HAL-010; no hay `docs/dominio/` | Fase 4 | FtM como formato, implementación .NET | Alta |
| P-07 | ¿Qué es exactamente el modo light (fuentes, frescura aceptable, precio)? ¿Puede compartirse un resultado de fuente pública entre clientes? | ADR 0012 dejó en pausa la reutilización entre clientes; HAL-010 | E3.1, E3.5 (2) | Light = solo reutilización dentro del mismo cliente hasta decisión legal | **Bloqueante** para E3.5 (2) |
| P-08 | ¿Está aprobado el envío de datos a Azure AI Foundry (D-8)? ¿En qué región está el recurso? | HAL-007; `docs/audit/backlog.md:37` | E5.2 | No aprobado; Foundry permanece apagado | Media |
| P-09 | ¿Qué plazos de conservación aplican por clase de dato (D-9)? ¿Qué exige la normativa profesional de EY para la evidencia de encargos? | HAL-003; Ley 29733 y DS 016-2024-JUS | E1.8, E3.5 | Ninguno; no se borra nada hasta decidir | **Bloqueante** para E1.8 |
| P-10 | ¿Se han rotado las credenciales de INDECOPI de la migración `V20261203000200`? ¿Decide Seguridad reescribir el historial? | HAL-001; WP-02 bloqueado (`docs/audit/backlog.md:69`) | E1.1 | No rotadas | **Bloqueante** |
| P-11 | ~~¿El workflow reutilizable `dotnet-verify` ejecuta `tests/Radar.IntegrationTests`?~~ **Respondida:** sí, 276 pruebas aprobadas en el job «verify / Build and test» de la PR #212 | HAL-023 reclasificado a Bajo | — | — | Cerrada |
| P-12 | ¿Cuándo y cómo habrá entornos stg y prod (suscripción, red, aprobaciones)? | `cd.yml` solo despliega a QA (HAL-024) | E2.12, salida a clientes | Antes del primer cliente real | Alta |
| P-13 | ¿Cuál es la lista de las 32 fuentes planificadas que cita el contexto de producto, y cuál la cifra oficial de fuentes (64 scrapers, 82 filas en catálogo, «75 fuentes» en ADR 0014, «ocho activas» en README)? | Cifras contradictorias (HAL-006 y C-1…C-9 de [06](06-documentacion.md)) | E1.4 | El catálogo de migraciones es la verdad | Media |
| P-14 | Los nombres de `foundry-v1-cases.json` y `calidad.html`, ¿son personas reales? | HAL-031 | E1.3, E0.4 | Por confirmar; se trata como Crítico si son reales | **Bloqueante** para E0.4 |
| P-15 | ¿Los brokers Kafka de QA están aislados en red? ¿Se planea TLS/SASL? | Sin `SecurityProtocol`/SASL en el repositorio; requiere cambio en el chassis (HAL-020, WP-11) | E2.11 | Red privada de las VM de QA | Media |
| P-16 | ¿Dónde terminan los logs de la API y el worker, quién tiene acceso y cuánto se conservan? | HAL-005 | E1.2 (alcance de limpieza histórica) | Logs de contenedor en la VM | Media |
| P-17 | ¿Qué valores tendrá el catálogo de finalidades de consulta? | HAL-004; ADR propuesto 0004 | E1.6 (paso obligatorio) | Lista de ejemplo del ADR propuesto | Alta |
| P-18 | ¿Se acepta o descarta el ADR 0010 (Power BI), que sigue «Propuesta»? | Estado sin cerrar | Exposición de datos a BI | Sin integración activa | Baja |

## 2. Supuestos de la auditoría

| ID | Supuesto | Efecto si es falso |
| --- | --- | --- |
| S-01 | El estado de `origin/main` en la fecha de la auditoría representa lo desplegado en QA | Algunas evidencias pueden no aplicar a QA |
| S-02 | Las fuentes activas son las que dejan activas las migraciones (sin cambios manuales en BD) | La cobertura real de QA puede diferir del informe de E1.4 |
| S-03 | El volumen esperado es el de ADR 0011 (clases de carga y cuotas) | Si es mucho mayor, revisar la opción B (servicio de ingesta separado) de [07](07-arquitectura-objetivo.md) |
| S-04 | La firma necesita conservar evidencia de encargos durante años | Cambia los plazos de E1.8 |
| S-05 | Los datos del modo light provienen de fuentes públicas que admiten reutilización | Si no, E3.5 (2) no se hace |
| S-06 | No hay restricción corporativa contra Python | Si la hay, E4.4 se resuelve en .NET |
| S-07 | Los esfuerzos se estimaron para una persona con conocimiento del código | Con personas nuevas, multiplicar por 1,5–2 |

## 3. Cómo cerrar una pregunta

1. Registrar la respuesta y quién la dio en esta tabla (o en la decisión D-n equivalente de `docs/audit/backlog.md`).
2. Si cambia un hallazgo, actualizar [04-hallazgos.md](04-hallazgos.md); si cambia un paso, [08-plan-migracion.md](08-plan-migracion.md).
3. Si la respuesta es una decisión de arquitectura, aceptar o rechazar el ADR propuesto correspondiente.
