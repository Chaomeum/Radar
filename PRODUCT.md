# Product

<!-- impeccable:product-schema 1 -->

> Escrito sin entrevista: la ronda de preguntas no tuvo respuesta. Lo marcado **(inferido)** sale del pedido del
> usuario y del repositorio, y debe confirmarse.

## Platform

web

## Users

- **Administrador de EY (`Admin`)**: personal de EY Forensic. Elige con qué aplicación y cliente trabaja, administra
  clientes, fuentes por cliente, aplicaciones, integración (webhooks) y usuarios. Revisa el historial de ejecuciones.
- **Operador de EY (`Operator`)**: personal de EY. Ve todos los clientes y elige con cuál trabajar; no administra.
- **Usuario cliente (`Client`)**: persona de la empresa cliente. Está atado a uno o más clientes, nunca ve el selector
  de aplicación ni Administración, y tiene las fuentes en solo lectura.

El trabajo diario: dar de alta y mantener la cartera de terceros, lanzar búsquedas sobre personas y empresas, revisar
resultados y hallazgos, programar el monitoreo periódico y enterarse de los cambios.

## Product Purpose

Radar busca información adversa y antecedentes de personas y empresas en listas de sanciones, registros públicos y
medios adversos, clasifica lo que encuentra según el Mapeo de Riesgos y devuelve un resultado normalizado con su nivel
de riesgo y sus evidencias. El portal es la cara humana de un servicio que otras aplicaciones consumen por API.

## Positioning

Radar es agnóstico: no conoce iHub AI, Integrity+ ni ningún otro producto. El mismo motor sirve a varias aplicaciones,
y cada aplicación actúa por varios clientes con fuentes propias. El contexto **Aplicación › Cliente** es la unidad de
trabajo de todo el portal.

## Operating Context

- Personal de EY en escritorio, en jornada laboral, alternando entre clientes varias veces al día **(inferido)**.
- Usuarios cliente que entran desde enlaces de correo (`?cliente=`) para ver cambios del monitoreo.
- Escala esperada del selector: 10 a 30 aplicaciones y decenas de clientes por aplicación **(inferido)**.

## Capabilities and Constraints

- Angular 22 standalone con signals, kit de UI propio sobre `@angular/cdk` (ADR 0002), tokens en
  `web/src/app/styles/_tokens.scss`, Inter autoalojada.
- WCAG 2.2 AA; `axe-core` corre en CI sobre cada pantalla.
- UI en español; identificadores y contrato en inglés.
- El rol en la UI es solo UX: la API impone la autorización.
- Notificaciones del portal: hoy hay campana con contador y página de notificaciones; no existe «archivar» en la API
  **(sin decidir)**.
- Una sección de «Configuración» de usuario es una propuesta visual sin validar **(sin decidir)**.

## Brand Commitments

- Nombre «Radar», firma «EY Forensic».
- Amarillo EY (`#FFE600`) como acento de marca; el resto de la identidad es libre **(inferido)**.
- Referentes de acabado citados por el usuario: Vercel (microinteracciones, detalle) y Claude (identidad propia,
  minimalista, elegante). Son la vara de calidad, no un estilo a copiar.

## Evidence on Hand

- Capturas del portal actual y bocetos del usuario (menú de usuario, panel de notificaciones).
- No hay métricas de uso ni testimonios; no inventarlos.

## Product Principles

1. El contexto es explícito: siempre se sabe para qué aplicación y cliente se está actuando.
2. Cada rol ve solo lo suyo; lo que no puede usar no aparece.
3. Denso y calmado: la tarea manda, la marca vive en el detalle.
4. Nada se pierde: cambiar de contexto con trabajo sin guardar pregunta antes.

## Accessibility & Inclusion

WCAG 2.2 AA: teclado completo, foco visible, regiones `aria-live` para estados asíncronos, diálogos con foco atrapado.
