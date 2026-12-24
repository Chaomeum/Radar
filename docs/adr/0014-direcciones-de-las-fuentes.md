# ADR 0014: direcciones de las fuentes administrables, con historial

- **Estado:** Aceptada.
- **Fecha:** 2026-12-14

## Contexto

Dos fuentes de Perú dejaron de responder en QA: FR por tiempo de espera desde el 2026-12-11 y OEFA con HTTP 500 desde el
2026-12-12. Para revisar o cambiar sus direcciones hay que leer el código y desplegar. Hoy:

- Solo 16 de 75 fuentes guardan sus direcciones en `radar.sources.settings`. Las otras 59 las tienen como constantes en
  el código; INTERPOL, en el worker de Python.
- La API de administración ya permite cambiar `settings` con `PATCH` y lo valida `SourceSettingsRules`: solo `http` o
  `https` absolutas, sin credenciales, solo hosts que la fuente ya usa o que el operador permite en
  `Radar:Sources:AllowedHosts`, y nunca direcciones privadas. `SafeWebFetcher` vuelve a comprobar el DNS al descargar.
- No queda registro de quién cambió qué, ni cuándo.
- El portal no muestra las direcciones.
- La vista de administración enmascara los secretos, pero muestra en claro identificadores como el usuario y el
  *client id* de INDECOPI.
- La lista en caché (`CachedValue<T>`) no depende de la dirección: un cambio tarda en aplicarse lo que dure la caché, de
  6 a 12 horas.

Una dirección de fuente decide contra qué se compara a una persona. Cambiarla mal oculta coincidencias de sanciones sin
que nadie lo note, así que es un cambio de configuración sensible.

## Decisión

### Datos

1. **Todas las direcciones viven en `settings`.** Una migración copia las direcciones por defecto de cada fuente sin
   pisar las claves que ya existen. Los scrapers leen la clave y usan la constante solo como valor por defecto. Una
   prueba falla si una constante y el valor sembrado difieren.
2. **El valor por defecto se conserva** para poder restaurarlo.
3. **Historial de cambios.** La tabla `radar.source_changes` registra la fuente, la clave, el valor anterior y el nuevo,
   quién y cuándo. Los secretos se registran enmascarados. También escribe aquí el `PATCH` de `settings` que ya existe.
4. **Sitio oficial.** Una columna `website_url` en `radar.sources` da el sitio público de la fuente para el catálogo.

### Acceso (RBAC)

| Acción | Quién | Política |
| --- | --- | --- |
| Ver el sitio oficial de una fuente | Todos los roles | `ReadCatalog` |
| Ver las direcciones técnicas y su historial | Administrador y Operador | `SelectSources`, con tenant, sin `[ApiKeyAccess]` |
| Cambiar una dirección o restaurarla | Solo Administrador | `ManageSources` |

Las claves de API no ven direcciones técnicas: el [ADR 0013](0013-claves-de-api-por-aplicacion.md) las limita al uso de
cliente y deniega lo que no lleva `[ApiKeyAccess]`. El rol Cliente solo ve el sitio oficial: las direcciones técnicas
revelan cómo se consulta cada fuente y no le sirven.

### Endpoints

- `GET /api/v1/sources/{code}/endpoints` y `GET /api/v1/sources/{code}/endpoints/changes`: lectura para Administrador y
  Operador.
- `PUT /api/v1/admin/sources/{code}/endpoints/{key}`: cambia una dirección. Se valida con `SourceSettingsRules`.
- `DELETE /api/v1/admin/sources/{code}/endpoints/{key}`: restaura el valor por defecto.
- `GET /api/v1/admin/sources/{code}/changes`: el historial completo de `settings`.

### Caché

La caché de la lista se indexa por la dirección. Una dirección nueva se usa en la siguiente búsqueda, y nunca se sirve la
copia de la dirección anterior como si fuera de la nueva.

### Enmascarado

Además de los secretos, se enmascaran los identificadores de cuenta (`username`, `user`, `clientId`, `login`) en las
vistas y en el historial.

## Fundamento

- **Configuración externa** ([*External Configuration Store*](https://learn.microsoft.com/en-us/azure/architecture/patterns/external-configuration-store)):
  la configuración que cambia sin cambiar el código sale del binario y se administra en un único lugar. La base de datos
  ya es ese lugar para `settings`, y los valores llegan al worker en cada mensaje de búsqueda. No hace falta otro
  almacén.
- **Mínimo privilegio** (Well-Architected, [SE:05 *Identity and access management*](https://learn.microsoft.com/en-us/azure/well-architected/security/identity-access)):
  leer no es lo mismo que cambiar; cada rol recibe solo lo que necesita para su trabajo.
- **Auditoría de cambios de configuración** (Well-Architected, [OE:11 *Safe deployment practices*](https://learn.microsoft.com/en-us/azure/well-architected/operational-excellence/safe-deployments)
  y SE:10 *Monitoring and threat detection*): un cambio que altera el resultado del cribado debe poder atribuirse y
  revertirse. El historial y el `DELETE` que restaura lo permiten sin desplegar.
- **Defensa contra SSRF**: la lista de hosts permitidos se valida al guardar y el DNS se comprueba al descargar
  (`SafeWebFetcher`). Así, un administrador no puede apuntar el worker a la red interna.

## Alternativas descartadas

- **Columnas de URL en `radar.sources`.** Cada fuente usa de una a cuatro direcciones con nombres propios. `settings` ya
  las admite y ya viaja al worker; con columnas habría que cambiar el contrato del mensaje.
- **Dejar las direcciones en el código y documentarlas.** Cambiarlas seguiría exigiendo un despliegue, que es justo lo
  que se quiere evitar.
- **Permitir que el Operador las cambie.** Una dirección mal puesta afecta a todos los tenants. El cambio queda en manos
  de quien administra la plataforma.

## Consecuencias

- El cambio se entrega en tres PR, y cada uno deja `main` publicable:
  1. Las direcciones pasan a `settings` y la caché se indexa por dirección.
  2. La API y el historial.
  3. La sección «Direcciones» del portal.
  INTERPOL (Python) va en un PR aparte.
- Hace falta conservar la copia durable de la última lista buena. Hoy, si la fuente falla justo después de un despliegue,
  la búsqueda queda sin datos de esa fuente. Se tratará en un ADR propio, después de esta caché por dirección.
