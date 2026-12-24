# ADR 0005: Política de `ConfigureAwait`

- **Estado:** Aceptada
- **Fecha:** 2026-12-15

## Contexto

El código tenía `.ConfigureAwait(false)` repartido de forma desigual (CODE-011). Radar es una aplicación ASP.NET Core
y un servicio de fondo: no hay contexto de sincronización que capturar, así que el llamado no aporta nada y ensucia el
código.

## Decisión

No se usa `ConfigureAwait(false)` en `src/`. La regla CA2007 queda apagada en `.editorconfig` y la prueba
`AsyncPolicyTests` falla si reaparece en `src/` o si se reactiva la regla.

## Consecuencias

- Si se publica una librería para un contexto con sincronización (UI, ASP.NET clásico), esa librería debe revisar esta
  decisión.
