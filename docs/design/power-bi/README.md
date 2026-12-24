# Maquetas de los tableros Power BI

Maquetas HTML estáticas de los tableros de Power BI incrustados en el portal de Radar (ruta propuesta
`/tableros`). Sirven para que, cuando se levanten los bloqueos (capacidad de Power BI, *gateway*, autorización
de TI, WP-31), la integración en el portal sea directa, y documentan las decisiones de calidad.

Fuente de verdad: [ADR 0010](../../adr/0010-tableros-power-bi.md) y las vistas `reporting.v1_*` de
`src/Radar.Api/Resources/Db/Migration/V20261213000300__reporting_views_v1.sql`.

Los archivos están en [`web/public/maquetas/power-bi/`](../../../web/public/maquetas/power-bi/) para que el portal
los publique tal cual: en QA, `https://afv.ey.com/radar/maquetas/power-bi/index.html`. Contienen solo datos
ficticios y no requieren iniciar sesión.

Pasos para llevar los tableros a producción (capacidad, gateway, modelo, RLS, API y portal):
[puesta-en-marcha.md](puesta-en-marcha.md).

## Cómo abrirlas

En el portal: menú **Análisis › Tableros** (`/tableros/terceros`, `/uso`, `/estados`, `/calidad`). La página
`pages/power-bi` muestra cada maqueta en un iframe con `?embed=1&rol=client|staff`: la maqueta oculta su propio menú,
fija el rol del usuario del portal y sus enlaces entre maquetas navegan el portal. El rol Cliente solo ve
«Terceros» y «Uso»; «Estados» y «Calidad» contienen notas internas. nginx solo permite incrustar `/maquetas/`
y solo desde el mismo origen (`X-Frame-Options: SAMEORIGIN`, `frame-ancestors 'self'`); el resto sigue en `DENY`.
Cuando exista la integración (PR B de la [puesta en marcha](puesta-en-marcha.md)), el iframe de la maqueta se
sustituye por el informe de Power BI en la misma ruta.

También se pueden abrir sueltas: `index.html` en un navegador (desde el portal desplegado o desde el disco). No hay
compilación, CDN, fuentes web ni imágenes externas. Todo es legible sin JavaScript; `assets/mockup.js` solo cambia de
rol/estado, abre el menú en pantallas pequeñas y activa el modo incrustado. La CSP del portal (`script-src 'self'`)
bloquea los `<script>` en línea y los atributos `on…`, así que todo el JS va en ese archivo.

## Archivos

| Archivo | Contenido |
| --- | --- |
| `assets/mockup.css` | Hoja de estilos única: tokens (espejo de `_tokens.scss`), shell y componentes. |
| `assets/mockup.js` | Marca `<html class="js">`, botón de menú, selector de rol, formularios de parámetros sin envío y modo incrustado (`?embed=1&rol=`). |
| `index.html` | Portada `/tableros`: cambio de rol (Personal EY / Cliente) y enlaces a los tableros. |
| `estados.html` | Estados del área incrustada (carga, sin datos, sin permiso, capacidad, token, desactualizado, error). |
| `terceros.html` | Tablero «Terceros y coincidencias» (otro autor). |
| `uso.html` | Tablero «Uso y periodicidad» (otro autor). |
| `calidad.html` | Decisiones de calidad (otro autor). |

## Contrato de clases CSS

Todas las páginas enlazan `assets/mockup.css` y `assets/mockup.js` en `<head>` y copian el *shell*
(`<header class="side">…</header>` más `<main id="contenido" class="main">`) de `index.html`; solo cambia
`aria-current="page"` en el menú. No añadas `<script>` en línea ni atributos `on…`: la CSP del portal los bloquea.

| Clase | Uso |
| --- | --- |
| `.shell`, `.side`, `.main` | Cuadrícula del portal, barra lateral y área principal. |
| `.brand`, `.ctx`, `.nav-group`, `.side-user`, `.menu-toggle` | Piezas de la barra lateral. |
| `.skip-link`, `.sr-only` | Enlace «Saltar al contenido» y texto solo para lectores de pantalla. |
| `.mock-banner` | Aviso de maqueta con datos ficticios. |
| `.page-head`, `.breadcrumb` | Cabecera de página (un único `h1`) y migas. |
| `.filter-bar`, `.field` (`.readonly`, `.hint`) | Barra de parámetros: cliente, periodo, umbral, contar manuales. |
| `.role-badge` (`.client`), `.role-switch` | Insignia de rol y selector de rol de la maqueta. |
| `.btn` (`.secondary`) | Botones y enlaces con aspecto de botón. |
| `.grid` + `.cols-2/3/4`, `.card` | Rejillas y tarjetas. |
| `.kpi` con `.kpi-label`, `.kpi-value`, `.kpi-delta` | Tarjeta de indicador (franja `T0`/`U0`). |
| `figure.chart-card` + `figcaption` | Tarjeta de gráfico; dentro un `<svg role="img">` con `<title>`/`<desc>` y `<details><summary>Ver datos</summary><table>`. |
| `.svg-axis`, `.svg-text` (`.muted`), `.fill-1…5` | Ayudas para gráficos SVG. |
| `.bars`, `.bar-row`, `.bar-track`, `.bar` (`.s1/.s3/.s4/.s5`), `.bar-value` | Barras horizontales HTML; ancho con `style="--w: 42%"`. |
| `.stack`, `.seg` (`.s1/.s3`, `.p-stripe`, `.p-dots`), `.legend` + `.swatch` | Barra apilada; el patrón evita depender solo del color. |
| `.table-wrap`, `.data-table` (`td.num`) | Tabla de datos con desplazamiento horizontal. |
| `.badge` (`.high/.medium/.low/.info/.none`) | Estado o riesgo: siempre con texto. |
| `.source-note` | Nota visible `Fuente: reporting.v1_… (campo1, campo2)` y regla del KPI. |
| `.embed`, `.embed-bar`, `.embed-body`, `.embed-foot`, `.refresh-note` (`.stale`) | Marco del iframe de Power BI, leyenda «Power BI Embedded» y «Datos actualizados al …». |
| `.skeleton`, `.skel` (`.block`, `.w-30`, `.w-60`) | Carga; la animación se desactiva con `prefers-reduced-motion`. |
| `.state` (`.error`, `.warn`), `.actions`, `.alert` (`.info/.warn/.error`) | Estado vacío o de error con acción de recuperación. |
| `.blocked` | Marcador de visual bloqueado (p. ej. `T6`). |

Los colores solo se usan mediante variables CSS (`var(--…)`); no escribas colores en las páginas.
Las series de gráficos usan `--series-1…5`, siempre acompañadas de etiquetas o patrones.

## Reglas de datos ficticios

- Un cliente ficticio: «Compañía Minera Demo S.A.» (la vista EY puede listar 2–3 más); terceros: personas jurídicas ficticias.
- Sin nombres ni documentos de personas naturales: solo conteos agregados o «Persona natural (oculto hasta WP-31)».
- Usuarios como rol («Analista 1», «Supervisor 2»); búsquedas automáticas como «Monitoreo»; integraciones por nombre de aplicación.
- Sin secretos ni valores internos: GUID, identificadores de tenant/cliente/informe, *hostnames*, URL internas, nombres de clientes reales.
- Todo campo citado debe existir en las vistas `reporting.v1_*`.

## Identificadores de visuales

Cada visual lleva `data-visual="<ID>"` y una nota de fuente visible.

- `terceros.html`: `T0` KPI; `T1` riesgo; `T2` país; `T3` sector; `T4` coincidencias por fuente/lista; `T5` terceros de mayor riesgo; `T6` evolución del riesgo (bloqueado, fuera de alcance).
- `uso.html`: `U0` KPI; `U1` búsquedas por periodo; `U2` por usuario (rol) y aplicación; `U3` cumplimiento de monitoreo; `U4` ventanas ejecutadas vs. esperadas; `U5` terceros sin búsqueda reciente.
- `estados.html`: `S1`–`S7`; `index.html`: `IDX-TERCEROS`, `IDX-USO`.
- Parámetros del informe: cliente (selector para personal EY; fijo y de solo lectura para `Client`), periodo, «umbral de búsqueda reciente» (días), «contar búsquedas manuales» (sí/no).
