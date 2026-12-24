# Radar anterior vs. Radar nuevo

Resumen para gerencia. El Radar anterior (`fv-integrity-radar`) funciona, pero está acoplado a Integrity+. El nuevo
(`fv-integrity-ai-radar-service`) se construye como un **servicio independiente** que cualquier proyecto de EY puede consumir.

## En una frase

> Antes, cada proyecto traía su propio Radar y sus propias tablas. Ahora hay **un solo Radar, una sola base de datos y una API**
> que usan todos los proyectos (iHub AI, Integrity+, Spots…), con las fuentes y los clientes administrados desde un portal.

## Comparación

| Tema | Radar anterior | Radar nuevo |
| --- | --- | --- |
| **Consumo** | Pensado para Integrity+. Para usarlo en otro proyecto hay que integrarlo y copiar sus tablas (unas 100) en la base de cada uno. | Servicio agnóstico: API REST `/api/v1` con OpenAPI/Swagger y webhooks firmados (HMAC). Cualquier proyecto autorizado lo consume sin conocer sus modelos. |
| **Base de datos** | Tablas repartidas por cada proyecto/base de datos. | **Una sola base `radar`** con tablas genéricas. Aislamiento lógico por proyecto y cliente. |
| **Agregar una fuente** | Un script por fuente y cambios de código/tablas. | Una fila en el catálogo `sources` más una clase; **sin migraciones ni tablas nuevas**. El detalle de cada fuente va en un `payload` JSON versionado. |
| **Tecnología** | Python + Azure Functions. | .NET 10 (mismo chassis y patrones que iHub AI) y Python solo para las fuentes con anti-bot. Conviven y hablan solo por Kafka. |
| **Medios adversos** | Palabras clave fijas (corrupción, terrorismo, robo, mafia…); si faltaba un sinónimo, se perdía el hallazgo. | Búsqueda amplia por el nombre y **clasificación por significado**. La taxonomía de riesgos y sus sinónimos viven en la base de datos. Funciona sin IA y se conecta a un modelo de Azure AI Foundry cuando se active (sin claves, con identidad de Azure). |
| **Datos de entrada** | Varios campos, algunos opcionales. | Mínimos: `name`, `type`, `country` (acepta «Perú» o «PE») y `taxId`. Si una fuente necesita un dato que no llegó, esa fuente queda `Skipped` con su motivo y no frena a las demás. |
| **Resultados** | Específicos de cada fuente. | Hallazgos normalizados (`findings`) con categoría, severidad, evidencia (captura/PDF) y versión del clasificador, para auditoría. |
| **Fuentes** | Las del Radar anterior. | **30 fuentes activas** (sanciones, tributarias, judiciales, listas policiales y medios adversos), de OFAC y ONU a INTERPOL, SUNAT y PJ. |
| **Operación** | Sin portal propio. | Portal web: búsquedas, detalle por fuente, historial de ejecuciones, clientes y fuentes por proyecto, usuarios. Cancelar una búsqueda en curso. |
| **Acceso** | — | Login SSO con Entra ID (tabla `users`, roles Admin/Operator); los proyectos consumidores entran con credenciales de aplicación. |
| **Costo** | Dependía de proveedores externos de scraping. | Arranca de bajo costo: todo corre local o en un contenedor; la IA es opcional. |
| **Despliegue** | — | Dockerizado (API, worker C#, worker Python y web) para la VM de QA; en local se levanta con `./scripts/radar.ps1`. |
| **Calidad** | — | Pruebas unitarias y de arquitectura automatizadas (más de 360) y reglas de arquitectura que se verifican en cada build. |

## Qué gana el negocio

1. **Reutilización:** un proyecto nuevo se conecta en horas (credenciales + webhook), no en semanas.
2. **Un solo lugar para auditar:** todas las búsquedas, hallazgos y evidencias en una base, con trazabilidad por cliente.
3. **Menos mantenimiento:** una fuente nueva o una corrección benefician a todos los proyectos a la vez.
4. **Mejor detección de medios adversos:** se pierden menos hallazgos por sinónimos y hay explicación del porqué (resumen y cita).
5. **Control de costos:** cada cliente elige qué fuentes consulta, y se reutilizan resultados vigentes.

## Alcance actual y siguientes pasos

- **Hecho:** API, workers, 30 fuentes, portal, login, Docker y documentación.
- **Pendiente para QA:** app registration en Entra, definir base de datos/Kafka/almacenamiento de evidencias en la VM02 y el
  despliegue (pipeline o runbook).
- **Decisión pendiente:** fuentes con captcha o identificación del consultante (por ejemplo, el CEJ del Poder Judicial)
  requieren una decisión legal o de negocio antes de automatizarlas.
- **Opcional:** activar la clasificación con IA (Azure AI Foundry) para medios adversos.
