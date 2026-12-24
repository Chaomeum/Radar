# ADR 0002: Kit de UI propio sobre Angular CDK (D-15)

- **Estado:** Aceptada (revisable si EY confirma una librería obligatoria)
- **Fecha:** 2026-12-04

## Contexto

La auditoría (UX-019) señaló que cada página del portal reimplementa botones, tablas, paginadores, diálogos y selectores
con CSS copiado. La decisión D-15 preguntaba si EY exige un sistema de diseño. No hay ningún mandato confirmado.

## Decisión

Construir un kit propio en `web/src/app/shared/ui/`, apoyado en `@angular/cdk` (ya es dependencia) y en los tokens de
`web/src/app/styles/_tokens.scss`. No se adopta Angular Material ni se agrega ninguna dependencia nueva. El aspecto y el
comportamiento del portal no cambian. El detalle de los componentes está en [docs/ui-kit.md](../ui-kit.md).

## Consecuencias

- Una sola implementación de diálogo (foco atrapado, Escape, clic fuera), paginador, botón de icono y selector de
  fuentes; las páginas se vuelven más cortas.
- Los colores salen de los tokens. `web/scripts/check-conventions.mjs` (parte de `pnpm test`) falla ante un hex suelto o
  una página de más de 400 líneas.
- Si EY confirma una librería obligatoria, el kit es la única capa a reemplazar: las páginas solo conocen `ui-*`.
- Un linter (`ng lint`) queda pendiente porque requiere una dependencia nueva (`angular-eslint`); se decide aparte.
