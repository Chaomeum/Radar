# Kit de UI del portal

Componentes compartidos en `web/src/app/shared/ui/` (decisión en [ADR 0002](adr/0002-kit-ui-propio-sobre-cdk.md)). Se
importan desde `shared/ui` y solo usan los tokens de `styles/_tokens.scss`.

| Pieza | Uso |
| --- | --- |
| `ui-page-header` | Título (`heading`), descripción (contenido) y acciones (`<… actions>`), que se muestran DEBAJO del título; ponles un `ui-toolbar`. |
| `ui-toolbar` | Fila de botones alineada a la izquierda bajo el título (envuelve en móvil). Primaria en amarillo (`btn primary`), el resto `btn` con `ui-icon` al inicio. |
| `ui-icon` | Icono svg decorativo (`name`: search, filter, add, upload, download, refresh, scan, check, save, play, mail). |
| `ui-filter-bar` | Barra sobre la tabla: `ui-search-box` (crece) + `ui-filter-drawer`. |
| `ui-search-box` | Búsqueda con lupa, `[(value)]`; filtra en vivo con 300 ms de pausa (Enter aplica al instante). Sin botón «Filtrar». |
| `ui-filter-drawer` | Botón «Filtros» con globo (`ui-filter-badge`) que abre un panel lateral (pantalla completa en móvil) con subtítulo y pie «Limpiar filtros» (`(cleared)`). Los campos se proyectan como `ui-filter-field` (tarjeta con etiqueta + control; `controlId` enlaza el `label`). Los cambios se aplican al momento; Escape cierra. |
| `LatestRequest` / `activeFilters` | `live-request.ts`: `run(signal => api…)` cancela la consulta anterior (equivale a `switchMap`) y descarta respuestas viejas; `activeFilters(valores)` cuenta los filtros en uso para el globo. Las llamadas de lista de `RadarApi` aceptan `signal`. |
| `ui-empty-state` | Mensaje de «cargando» o «sin datos»; con `[live]="true"` se anuncia a lectores de pantalla. |
| `[uiIconButton]` | Botón o enlace de solo icono (`view`, `edit`, `enable`, `disable`, `delete`, `add`). Requiere `aria-label`. |
| `ui-pager` | Rango, filas por página y anterior/siguiente. Con `rangeLabel`, `pageCount` y `clampPage` de `paging.ts`; `PagingState` pagina listas en el cliente por clave. |
| `ui-country-select` | Lista desplegable de países ISO 3166-1 alfa-2 (`entities/countries.ts`); `[(value)]` es el código. |
| `ui-dialog` | Diálogo modal o panel lateral (`[drawer]`); foco atrapado, Escape y clic fuera lo cierran. `dialogRole="alertdialog"` y `[elevated]` para confirmaciones. `[heading]` pinta la cabecera estándar (título y X) de los diálogos centrados; el detalle de un registro usa `.details` y un pie `.bar` con «Cerrar» secundario. |
| `ui-switch` | Interruptor accesible (`role="switch"`, `aria-checked`, foco visible): `[(checked)]` y la etiqueta como contenido. Sustituye al antiguo `.switch` de checkbox. |
| `ui-source-picker` | Selector de fuentes con búsqueda, «marcar todas» y chips. `[(chosen)]` es un `ReadonlySet<string>`. |
| Clases globales (`_kit.scss`) | `.toolbar` (`.center`), `.table-card` / `.data-table` (misma tabla dentro de un diálogo) con `.scroll`, `.details` (lista de definición en dos columnas), `.summary-card`, `.chips`/`.chip`, `.actions`, `.name`, `.muted`, `.hide-xl/lg/md`. |

`ConfirmService` usa `ui-dialog` y es el único diálogo de confirmación del portal.

## Reglas

- Sin colores sueltos: usa `var(--…)`; si falta uno, agrégalo a `_tokens.scss`.
- Las páginas no pasan de 400 líneas: divide en componentes y mueve plantilla y estilos a archivos.
- Toda pieza nueva del kit lleva su prueba y se audita con axe (`shared/ui/ui-kit.spec.ts`).
- Toda `<table>` lleva su `ui-pager` (o un comentario `no-pager: motivo`); lo verifica `check-conventions`.
- `pnpm test` ejecuta primero `scripts/check-conventions.mjs`.

## Componentes de página añadidos

- `.form-section` + `.form-section-inner` (con `legend`) agrupan campos con aire; `.hint` es la ayuda bajo un campo.
- `.bar` es el pie de acciones: separado del último campo y alineado a la derecha.
- `.stats` / `.stat` son las tarjetas de resumen del inicio del cliente.
- `.picker-grid` / `.picker-card` son el selector de cliente del administrador.
- El rol decide la navegación: el administrador elige cliente (`ClientPicker`) y ve Administración; el cliente
  nunca ve el selector ni esas secciones (guards `adminOnly` / `clientOnly`; la API lo impone con 403).

## Controles nativos

select, input y 	extarea heredan del kit alto mínimo de 40 px, radio, borde y anillo de foco; el select lleva flecha propia y input[type=date] el mismo aspecto. No les pongas estilos locales de borde/fondo.
