# ADR 0001: El cliente es el tenant y las aplicaciones son canales

- **Estado:** Aceptada
- **Fecha:** 2026-12-01

## Contexto

El Radar anterior solo funcionaba dentro de Integrity+. Para integrarlo a otro proyecto había que copiar sus tablas
(alrededor de 100) en la base de datos de ese proyecto. El nuevo Radar tiene que ser un servicio agnóstico con una sola
base `radar`. Lo consumen iHub AI, Integrity+ o cualquier otra aplicación autorizada.

El primer diseño hacía a cada aplicación consumidora dueña de sus datos: un *consumer* por aplicación. Pero quien
contrata las fuentes y es dueño de la información es el cliente de EY. Eso trae dos casos:

- Un mismo cliente puede llegar por varias aplicaciones, por ejemplo por iHub AI y por Integrity+.
- Una aplicación como iHub AI atiende a muchos clientes con una sola identidad de servicio.

Había que decidir cuatro cosas: quién es dueño de los datos, quién elige las fuentes, cómo se identifica a quien llama y
cómo se aíslan los datos de cada cliente dentro de una sola base.

## Decisión

### Dos conceptos separados

| Concepto | Tabla | Qué guarda |
| --- | --- | --- |
| Cliente (*tenant*) | `tenants` | El dueño de los datos. Sus fuentes se eligen por aplicación (`tenant_sources`). |
| Aplicación (canal) | `applications` | El sistema que llama: el client id de su registro en Entra ID (`entra_app_id`), la URL de sus webhooks y el nombre de su secreto de firma (`webhook_secret_ref`). El secreto nunca se guarda. |
| Vínculo | `application_tenants` | Por qué clientes puede actuar cada aplicación. La relación es de muchos a muchos. |

### Identificación de la aplicación

> Modificada por el [ADR 0013](0013-claves-de-api-por-aplicacion.md): además del token de Entra ID, una aplicación puede
> identificarse con una clave de API emitida por Radar, solo para el uso de cliente.

Radar reconoce a la aplicación por el token de Entra ID. Compara el claim `azp` (tokens v2) o `appid` (tokens v1) con
`entra_app_id`. Si la aplicación no está registrada o está inactiva, responde 403 `APPLICATION_NOT_REGISTERED`. En
Development, la aplicación sale del header `X-Radar-Application`.

### Resolución del cliente

En cada endpoint que actúa por un cliente, `TenantRules.Choose` decide por cuál actúa la petición.

- **Con `X-Radar-Tenant`:**
  - Si el cliente no existe o está inactivo, responde 403 `TENANT_NOT_ALLOWED`.
  - Si la aplicación está vinculada a él, o tiene `Tenants.Manage`, actúa por ese cliente.
  - En cualquier otro caso, responde 403 `TENANT_NOT_ALLOWED`.
- **Sin `X-Radar-Tenant`,** decide según los clientes activos vinculados a la aplicación:

  | Clientes activos vinculados | Resultado |
  | --- | --- |
  | Uno | Actúa por ese cliente. |
  | Varios | 400 `TENANT_REQUIRED` |
  | Ninguno, y la aplicación tiene `Tenants.Manage` | 400 `TENANT_REQUIRED` |
  | Ninguno, sin `Tenants.Manage` | 403 `TENANT_NOT_ALLOWED` |

Los endpoints `admin/*` no actúan por un cliente, así que no llevan el header. Exigen `Tenants.Manage` o
`Sources.Manage`.

### Aislamiento lógico

- **Tablas con `tenant_id`.** Lo llevan todas las tablas con datos de un cliente: `subjects`, `screening_requests`,
  `screening_subjects`, `source_searches`, `source_results`, `findings`, `evidences` y `webhook_deliveries`.
- **Filtro global.** EF Core les aplica un filtro `tenant_id = cliente de la petición`. Fuera de una petición de cliente,
  el filtro no devuelve ninguna fila.
- **Procesos en segundo plano.** El outbox, la ingesta de resultados, el mantenimiento y los webhooks no actúan por un
  cliente. Por eso leen con `IgnoreQueryFilters` y copian el `tenant_id` de la búsqueda a todo lo que crean.

### Reglas que dependen del cliente

- **Fuentes efectivas.** Una búsqueda usa las fuentes activas en el catálogo que el cliente eligió, acotadas a las del
  campo `sources` si viene. Si se pide una fuente que el cliente no eligió, responde 422 `SOURCE_NOT_ENABLED`. Si no
  queda ninguna, responde 422 `NO_SOURCES_SELECTED`.
- **Caché por cliente.** `subjects` es única por (`tenant_id`, `subject_key`). Un resultado se reutiliza dentro del mismo
  cliente, aunque llegue por otra aplicación, y nunca entre clientes.
- **Idempotencia.** Se controla por (cliente, aplicación, `Idempotency-Key`), así que dos aplicaciones pueden usar la
  misma clave sin chocar.
- **Visibilidad.** La lista y el detalle de búsquedas filtran solo por cliente. Cualquier aplicación vinculada al cliente
  ve todas sus búsquedas.
- **`externalReference`.** Es opaca: Radar la guarda, la devuelve y permite filtrar por ella, pero no la interpreta.
- **Webhook.** Se envía a la aplicación que creó la búsqueda, con su URL y su secreto. El evento lleva el código del
  cliente en `tenant`.

## Consecuencias

**A favor**

- Hay una sola base y un solo esquema para todos los clientes y las aplicaciones. Integrar un sistema nuevo es
  registrar su aplicación y vincularla a sus clientes, sin copiar tablas.
- Las fuentes se eligen por aplicación y cliente: Aenza puede usar solo OFAC y SUNAT desde iHub AI y otras desde Integrity+.
- La caché se comparte entre las aplicaciones de un mismo cliente, pero nunca entre clientes.
- El aislamiento no depende de que cada consulta recuerde filtrar por cliente.

**A tener en cuenta**

- **El aislamiento es lógico.** Un error en el filtro, o un `IgnoreQueryFilters` mal usado, expondría datos de otro
  cliente. `TenantIsolationTests` verifica que todas las tablas con datos de un cliente estén filtradas. La prueba contra
  SQL Server real queda para las pruebas de integración.
- **No hay separación por canal.** Una aplicación ve también las búsquedas que hicieron las otras aplicaciones del mismo
  cliente. Si un cliente necesita separar canales, habrá que agregar un filtro por aplicación.
- **Las aplicaciones multicliente** deben mandar `X-Radar-Tenant` en cada llamada. Un header equivocado termina en 403,
  no en una fuga, porque se valida contra los vínculos.
- **Radar confía en la aplicación** para elegir, dentro de sus vínculos, el cliente de cada usuario. El portal de Radar
  resolverá el cliente a partir de su propio usuario.

## Alternativas descartadas

- **Un *consumer* por aplicación** (el diseño inicial). Un cliente que llega por dos aplicaciones tendría dos
  selecciones de fuentes y dos cachés. Además, una aplicación multicliente mezclaría los datos de sus clientes.
- **Una base por cliente.** Da un aislamiento físico fuerte, pero repite el problema del Radar anterior: muchas bases que
  migrar y operar. También encarece un arranque que debe ser de bajo costo.
- **El cliente como claim del token.** Obligaría a emitir un token por cliente, o a mantener roles o claims por cliente en
  Entra ID. No sirve para las aplicaciones que atienden a muchos clientes con una sola identidad de servicio. Por eso se
  usa el header, validado contra los vínculos.
