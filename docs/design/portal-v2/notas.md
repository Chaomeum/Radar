# Portal Radar v2 — propuesta de interfaz

Prototipo navegable (HTML, CSS y JS sin dependencias) para validar la nueva estructura del portal antes de tocar
Angular. Los datos son de demostración. Nada de esta carpeta se despliega.

## Cómo abrirlo

Abre `index.html` con doble clic (funciona desde `file://`). La barra inferior **Ver como** cambia de perfil:

| Perfil | Qué ve |
| --- | --- |
| Administrador EY (Ana Torres) | Todas las aplicaciones y clientes, sección **Administración** (marcada como «Global»). |
| Operador EY (Luis Rojas) | Todas las aplicaciones y clientes; sin Administración. Las rutas de admin muestran «Sin acceso». |
| Usuario cliente (Carla Méndez) | Solo sus clientes, en una lista plana sin columna de aplicaciones ni códigos internos. |

Atajos: `Ctrl/⌘ K` selector de contexto · `[` contraer barra lateral · `g` `i` Inicio · `g` `b` Nueva búsqueda ·
`?` lista de atajos · `Esc` cierra lo abierto.

Pantallas con diseño completo: **Inicio**, **Nueva búsqueda**, **Clientes y fuentes** y **Configuración**. El
resto muestra un marcador para recorrer la navegación.

## Decisiones clave

- **Tarjeta de contexto («credencial»).** Lo primero de la barra lateral es dónde estás trabajando. El color de la
  tarjeta identifica la **aplicación** y el sello guilloché (generado a partir del código del cliente) identifica al
  **cliente**. Cambiar de cliente cambia el sello; cambiar de aplicación cambia el color. Así se distingue el contexto
  sin leer el texto, lo que reduce errores de «busqué en el cliente equivocado».
- **Selector de contexto para más de 10 aplicaciones.** Panel de dos columnas (aplicaciones | clientes) con búsqueda
  global, recientes, contadores y navegación por teclado (↑ ↓ ← →). Al escribir se buscan clientes de todas las
  aplicaciones a la vez. En móvil, las aplicaciones pasan a una fila de chips fija sobre la lista de clientes.
- **Cambio de contexto seguro.** Si hay una búsqueda sin enviar, se pide confirmación antes de cambiar de cliente.
- **Amarillo EY solo para lo que se pulsa o está vivo** (acción principal, contexto activo, cambios sin revisar).
  El resto es papel y tinta; las tapas de color son el único color de marca adicional.
- **Menú de usuario** desde el pie de la barra lateral: tema (Sistema/Oscuro/Claro), comentarios en línea, ayuda,
  atajos y cerrar sesión. **Notificaciones** en la campana, con pestañas Bandeja | Correo | Archivo.
- **Administración** visualmente separada y marcada como «Global», porque no depende del cliente activo.
- **Sin barra de desplazamiento visible** en la barra lateral; el modo «riel» (60 px) deja solo iconos con tooltips.

## Sistema visual

| Elemento | Valor |
| --- | --- |
| Neutros | `--paper #f5f6f3`, `--paper-2 #ecede8`, `--sheet #fff`, tinta `#15181c` / `#4c535c` / `#61666f` |
| Tapas (una por aplicación) | navy, burgundy, forest, plum, teal, umber |
| Acento | EY yellow `#ffe600` (más `--lit` para filas vivas) |
| Estados | danger `#b42318`, warn `#8f5f00`, ok `#1a7343`, foco `#0b5cad` |
| Tipografía | Inter (UI, la misma fuente autoalojada del portal actual) y Azeret Mono (códigos y cifras) |
| Radios | 6 / 8 / 12 px |
| Movimiento | `cubic-bezier(0.16, 1, 0.3, 1)` para entradas; respeta `prefers-reduced-motion` |

El tema oscuro redefine los mismos tokens en `[data-theme='dark']` (ver `styles.css`).

## Configuración: ¿vale la pena?

Recomendación: **una Configuración ligera**, solo con lo que tiene valor real hoy.

| Bloque | Valor | Coste | Recomendación |
| --- | --- | --- | --- |
| Apariencia (tema, densidad, riel) | Medio | Bajo, solo frontend (`localStorage`) | Incluir |
| Contexto al iniciar (último usado / elegir siempre) | Alto para EY, que alterna entre clientes | Bajo, solo frontend | Incluir |
| Atajos de teclado | Bajo, pero es documentación | Nulo | Incluir como lista |
| Notificaciones personales | Alto | **Requiere API nueva**: hoy los destinatarios se definen por programación de monitoreo (`notifyEmails` / `notifyClientUsers`), no por usuario | Mostrar solo cuando exista la API |
| Perfil | Bajo: los datos vienen de Entra ID y son de solo lectura | Bajo | Mostrar en el menú de usuario, no como sección |

Para el cliente basta con Apariencia y Notificaciones. Para el administrador, las opciones que afectan a otros
(fuentes, usuarios, integración) siguen en **Administración**, no en Configuración.

## Huecos de API detectados

- Bandeja de notificaciones transversal a clientes y estado «archivado»: hoy las notificaciones son por tenant.
- Comentarios (feedback) desde el menú de usuario: no hay endpoint.
- Preferencias de notificación por usuario (ver tabla anterior).
- Contadores por aplicación en el selector: se pueden derivar del servicio de tenants actual.

## Supuestos a confirmar

- Hay entre 10 y 30 aplicaciones, con decenas de clientes cada una.
- Los operadores EY ven todos los clientes; los usuarios cliente solo los suyos.
- El amarillo EY es acento, no color de fondo.
- La página de decisión de concepto (alternativas visuales) se omitió; esta es la dirección elegida («impresión de
  seguridad»: guilloché, tapas de pasaporte, papel y tinta).

## Camino a Angular

1. Tokens nuevos en `web/src/app/styles/_tokens.scss` (sin colores fuera de tokens; lo exige
   `check-conventions.mjs`).
2. Selector de contexto, menú de usuario y notificaciones con `@angular/cdk/overlay` (no CdkMenu ni ListKeyManager,
   por el presupuesto del bundle inicial).
3. Tarjeta de contexto y selector alimentados por el `tenant.service` existente; el sello se genera en un componente
   SVG puro a partir del código del cliente.
4. Componentes de `pages/` y `widgets/` de menos de 400 líneas, con `ui-pager` en todas las tablas y WCAG 2.2 AA.
5. PRs pequeños: tokens → shell y barra lateral → selector → menús → Configuración (detrás de un interruptor de
   configuración hasta validarla).
