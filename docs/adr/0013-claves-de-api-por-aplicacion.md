# ADR 0013: claves de API por aplicación, además de Entra ID

- **Estado:** Aceptada. Modifica la sección «Identificación de la aplicación» del [ADR 0001](0001-tenant-cliente-aplicaciones-canales.md).
- **Fecha:** 2026-12-11

## Contexto

El [ADR 0001](0001-tenant-cliente-aplicaciones-canales.md) reconoce a la aplicación que llama solo por su token de
Entra ID (`azp` o `appid` contra `entra_app_id`). El criterio 1 de seguridad de la auditoría pide «Entra ID en cada
endpoint; nunca la autenticación de Development en un entorno desplegado» (SEC-001).

iHub AI quiere usar Radar desde sus formularios y flujos con el servicio externo «Radar», que ya está registrado. Se
revisó la integración en QA y en el código de iHub (`fv-integrity-ai-external-services` y
`fv-integrity-ai-configuration-service`, rama `main` del 2026-12-11):

- **El contrato ya encaja.** El componente «resultado externo» de iHub hace un `POST` en JSON con `externalReference` y
  la cabecera `Idempotency-Key` (`{workflowId}:{recordId}`). Luego consulta por `externalReference`, lee el id y pide
  los resultados hasta que `status` toma un valor de «terminado». Permite cabeceras fijas, como `X-Radar-Tenant`. Es
  lo que Radar ya ofrece con `POST /screenings`, `GET /screenings?externalReference=` y
  `GET /screenings/{id}/results`.
- **La autenticación no encaja.** iHub solo envía una clave de API en `X-Api-Key`, que guarda en su Key Vault. Su
  pantalla ofrece «Microsoft Entra ID», pero el servicio responde «La autenticación con Microsoft Entra ID aún no está
  disponible: usa API Key». Todavía no pide tokens por *client credentials*.
- **Radar no acepta claves.** Fuera de Development solo valida tokens de Entra ID, así que iHub recibe 401.

El marco Well-Architected de Microsoft (SE:05, [*Identity and access management*](https://learn.microsoft.com/en-us/azure/well-architected/security/identity-access))
prefiere que un proveedor de identidad autentique todo. También reconoce las claves precompartidas como una forma
válida de identificar a un sistema, siempre que el acceso que no se basa en una identidad «se restrinja y se audite
rigurosamente». Esta decisión sigue esa regla.

## Decisión

Radar acepta, además del token de Entra ID, **una clave de API emitida por Radar para una aplicación registrada**. La
clave solo sirve para el uso de cliente (crear y leer búsquedas). La administración sigue siendo solo con Entra ID.
Entra ID sigue siendo la forma preferida: cuando iHub lo soporte, se migra y se revocan sus claves.

### Cómo llega y cómo se elige el esquema

- La clave llega en la cabecera `X-Api-Key`, nunca en la URL.
- Un esquema de selección elige el validador por petición:

  | La petición trae | Validador |
  | --- | --- |
  | Solo `Authorization: Bearer …` | Entra ID, como hoy |
  | Solo `X-Api-Key` y las claves están activadas | Clave de API |
  | Las dos cabeceras | 401: no se adivina cuál vale |
  | Ninguna | 401, como hoy |

- La guarda de arranque no cambia: fuera de Development, `Jwt:Enabled` sigue siendo obligatorio. Las claves
  complementan a Entra ID; no lo reemplazan.
- El manejador de Development, que ya lee `X-Api-Key` de la configuración local, no se toca y nunca corre fuera de
  Development.

### Formato y almacenamiento

- Formato `rdr_{id}_{secreto}`. El `id` tiene 8 caracteres y es público. El `secreto` son 32 bytes aleatorios en base64url
  (256 bits), generados con `RandomNumberGenerator`.
- Radar guarda el `id` y el SHA-256 de la clave completa, nunca la clave. Como el secreto es aleatorio y largo, un hash
  rápido basta, igual que en los tokens de GitHub. La comparación es de tiempo constante
  (`CryptographicOperations.FixedTimeEquals`).
- La clave se muestra **una sola vez**, al crearla. Quien la recibe la guarda en su almacén de secretos; iHub la guarda en
  su Key Vault (`credentialRef`). Si se pierde, se emite otra.
- Nueva tabla `radar.application_api_keys`:

  | Columna | Qué guarda |
  | --- | --- |
  | `id`, `application_id` | La clave y su aplicación. |
  | `key_id` | El `id` público, único. |
  | `key_hash` | SHA-256 de la clave completa. |
  | `roles` | Roles que concede la clave (ver abajo). |
  | `created_at`, `created_by` | Cuándo y quién la emitió. |
  | `expires_at` | Vencimiento obligatorio. |
  | `revoked_at`, `revoked_by` | Revocación. |
  | `last_used_at` | Último uso, actualizado como mucho cada 5 minutos. |

### Qué puede hacer una clave

- **Roles permitidos:** `Screenings.Create`, `Screenings.Read` y `Sources.Select`. Se eligen al emitir la clave.
- **Roles prohibidos:** `Tenants.Manage` y `Sources.Manage`. Una clave nunca administra Radar ni actúa por cualquier
  cliente, así que los endpoints `admin/*` siguen siendo solo de Entra ID.
- **Aplicación:** la de la clave. Una aplicación inactiva responde 403 `APPLICATION_NOT_REGISTERED`, como hoy.
- **Cliente:** no cambia. `X-Radar-Tenant` se valida contra `application_tenants` con `TenantRules.Choose`. Una clave
  nunca da acceso a un cliente que no esté vinculado a su aplicación.
- **Búsquedas visibles:** solo las de su aplicación. Hoy la lectura de búsquedas (`GET /screenings`, el detalle, los
  resultados y la consulta por `externalReference`) filtra por cliente, no por aplicación; la búsqueda por
  `Idempotency-Key` ya filtra por los dos. Con una clave, esas lecturas también filtran por la aplicación, así que iHub
  no ve las búsquedas de otra aplicación del mismo cliente, y una `externalReference` repetida en otra aplicación no
  le devuelve una búsqueda ajena. Las peticiones con Entra ID y del portal no cambian.
- **Notificaciones:** no. `/notifications` es del portal y sus avisos son de todo el cliente, no de una aplicación, así
  que una clave no lo usa aunque tenga `Screenings.Read`.
- **Endpoints abiertos a claves:** por defecto, ninguno. Una clave recibe 403 en cualquier acción que no esté marcada de
  forma explícita para claves. Así, un endpoint nuevo nace cerrado y abrirlo es un cambio revisado: una prueba de
  arquitectura lista las acciones abiertas. Se abren las búsquedas que usa iHub (crear, listar, consultar por
  `externalReference`, detalle y resultados) y la descarga de evidencias, siempre filtradas por la aplicación de la
  clave. El panel, los proveedores, el monitoreo, las notificaciones y los reportes quedan para el portal y Entra ID.

### Ciclo de vida

- Las claves se administran con `Tenants.Manage`, es decir, por una persona de EY con Entra ID:

  | Endpoint | Qué hace |
  | --- | --- |
  | `POST /admin/applications/{code}/api-keys` | Emite una clave con sus roles y su vencimiento. Devuelve la clave una sola vez, con `Cache-Control: no-store`. |
  | `GET /admin/applications/{code}/api-keys` | Lista las claves: `id`, roles, fechas y estado; nunca el secreto ni el hash. |
  | `DELETE /admin/applications/{code}/api-keys/{id}` | Revoca la clave. Deja de valer en la siguiente petición. |

- El vencimiento es obligatorio: 180 días por defecto y como máximo 365.
- Cada aplicación tiene como mucho **dos claves activas**, para rotar sin corte: se emite la nueva, se cambia en iHub y
  se revoca la anterior.
- El portal muestra las claves en **Aplicaciones**, con «Emitir clave» (la muestra una vez, con botón para copiarla) y
  «Revocar».

### Auditoría y protección

- Cada petición autenticada con clave registra en su ámbito de log el `key_id`, la aplicación y el cliente, nunca la
  clave. Así se cumple «auditar rigurosamente» de SE:05.
- Los intentos fallidos se registran con el `key_id` si el formato es válido, y suman a la métrica
  `radar.auth.api_key.failures` (motivo: `unknown`, `revoked`, `expired`, `malformed`).
- El límite por cliente al crear búsquedas ([ADR 0011](0011-patrones-de-capacidad.md), paso 4) aplica igual.
- Un secreto de 256 bits no se puede adivinar por fuerza bruta. Aun así, todo fallo responde el mismo 401, sin decir si la
  clave existe.

### Activación

Detrás de `Radar:ApiKeys:Enabled`, apagado por defecto. Apagado, el esquema no se registra y `X-Api-Key` recibe 401
como hoy. Se enciende en QA cuando estén listos el validador, la administración y el portal.

### Criterio de seguridad que cambia

El criterio 1 de seguridad pasa a decir: «Entra ID, o una clave de API de Radar por aplicación con roles de cliente, en
cada endpoint; administración solo con Entra ID; nunca la autenticación de Development en un entorno desplegado». El
resto de SEC-001 no cambia.

## Consecuencias

**A favor**

- iHub AI se integra sin esperar a que soporte Entra ID. Con el contrato que ya tiene, solo hay que configurar su
  servicio externo (ver «Configuración en iHub AI»).
- Cualquier otro sistema que solo maneje claves de API puede integrarse con las mismas reglas.
- Cada clave es de una aplicación, tiene roles mínimos, vence, se puede revocar al instante y deja rastro de uso.
- El aislamiento por cliente no cambia: sigue en `application_tenants` y en el filtro global.

**A tener en cuenta**

- **Una clave es un secreto al portador.** Quien la tenga actúa como la aplicación hasta que venza o se revoque. Por eso
  vence, se puede revocar, no administra y solo viaja en una cabecera, sobre HTTPS.
- **Rotar es manual.** Radar no avisa del vencimiento en esta primera versión. Si iHub no rota a tiempo, sus llamadas
  reciben 401. Un aviso por correo antes del vencimiento queda como mejora.
- **Hay dos caminos de autenticación que probar.** Las pruebas de la API cubren los dos, incluido el caso de las dos
  cabeceras a la vez.
- **iHub sigue sin token de Entra ID.** Cuando lo soporte, la aplicación iHub se registra con su `entraAppId` y se
  revocan sus claves. Esta decisión no lo impide.

## Alternativas descartadas

- **Esperar a que iHub soporte Entra ID con *client credentials*.** Es lo ideal y sigue siendo el destino, pero no
  depende de Radar ni tiene fecha.
- **Un token de Entra ID fijo como cabecera en iHub.** Vence en alrededor de una hora y quedaría en claro en la definición
  del servicio de iHub.
- **Una clave compartida en la configuración de Radar**, como la de Development. No se puede revocar por aplicación, no
  vence y obliga a guardar el secreto en la configuración.
- **Una pasarela (Azure API Management) que cambie la clave por un token.** Suma infraestructura y costo que la plataforma
  no tiene hoy.
- **TLS mutuo con certificados.** iHub no lo soporta.

## Plan

PR pequeños; cada uno deja `main` desplegable:

1. Este ADR (solo documentación).
2. Migración `application_api_keys`, entidad y endpoints de administración. Pruebas con Testcontainers, incluida la
   cabecera `Cache-Control: no-store` al emitir. El validador aún no existe; la opción queda apagada.
3. Esquema de selección, validador de claves y resolución de la aplicación en `RequestContextFilter`, detrás de
   `Radar:ApiKeys:Enabled`. Pruebas: clave válida, desconocida, vencida, revocada, roles prohibidos, las dos cabeceras,
   la opción apagada, un cliente no vinculado y una búsqueda de otra aplicación del mismo cliente, que no se ve.
4. Portal: «Claves de API» en **Aplicaciones**.
5. Encender la opción en QA, emitir la clave de iHub y configurar su servicio externo.

## Configuración en iHub AI

En **Servicios externos → Radar**, una vez hecho el paso 5:

- **Conexión:**
  - URL base: la raíz pública de Radar.
  - Ruta del job: `/api/v1/screenings`.
  - Ruta para probar la conexión: `/health/live`.
  - Autenticación: API Key, con la clave emitida por Radar.
- **Parámetros de entrada** (tipo Texto), mapeados a los campos del formulario:
  - `subject.name` (obligatorio);
  - `subject.type` (`Company` o `Person`);
  - `subject.country` (por ejemplo `PE`);
  - `subject.taxId`.
- **Respuesta → Consulta de resultados:**

  | Campo | Valor |
  | --- | --- |
  | Cabeceras | `X-Radar-Tenant`: código del cliente en Radar. La aplicación sale de la clave; no hace falta `X-Radar-Application`. |
  | Ruta de consulta | `/api/v1/screenings?externalReference={reference}` |
  | Ruta del id | `content[0].id` |
  | Ruta de resultados | `/api/v1/screenings/{id}/results` |
  | Ruta del estado | `status` |
  | Valores de terminado | `Completed`, `CompletedWithErrors` |

- **Diseños:** agregar el componente «resultado externo» que apunte al servicio Radar.
