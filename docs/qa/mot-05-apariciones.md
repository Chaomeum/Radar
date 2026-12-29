# MOT-05 · Apariciones y publicaciones en medios adversos

Cambio `d302372` sobre `8e029e1`. Validación aislada con respuestas RSS simuladas y reloj fijo.

## Cómo leer la evidencia

En el HTML de la fuente AM, la tabla de ediciones identifica cada consulta por número, proveedor, mercado y URL. Cada aparición de una publicación revisada remite a esa edición, página y posición entre los elementos RSS interpretados. Los tres números comienzan en uno. La posición puede variar entre búsquedas.

Radar revisa una publicación por URL canónica y conserva sus apariciones en `articles[].appearances`. Si las versiones difieren, prioriza la más reciente y luego el extracto más largo. Se conserva el texto de una versión. Las coordenadas permiten rastrear repeticiones, pero no reconstruir cada versión del texto. Una página repetida también cuenta como aparición y detiene la paginación cuando no trae direcciones nuevas.

Las URL distintas se evalúan por separado. La tabla de hechos permite revisar las URL agrupadas tras la clasificación. Sigue vigente la heurística de URL o titular normalizado y fechas cercanas. Puede agrupar hechos distintos si ambas notas resultan adversas. El HTML permite inspeccionar la agrupación. Todavía no existe una acción para separarla manualmente.

## Resultados

| Prueba | Resultado observado |
| --- | --- |
| T12, invertir siete apariciones | Cinco publicaciones, un hecho, un hallazgo, misma severidad y ningún cambio en monitoreo. El HTML contiene siete filas de procedencia y cinco de agrupación. |
| T12, repetir página con una plaza de clasificación | Dos apariciones, una publicación clasificada y un hallazgo. |
| T13, mismo título para dos empresas en enlaces diferentes | Ambas publicaciones conservadas. Solo la URL de la empresa consultada figura en el hecho en ambos órdenes. |
| T12 y T14, condena seguida de absolución | Sigue apareciendo un segundo hallazgo bajo. La prueba documenta el defecto. Falta resolver el tratamiento de rectificaciones y roles. |

Pasaron 148 pruebas .NET aisladas, incluidas pruebas de caracterización de defectos conocidos. El conjunto incluye contratos, fuentes y una selección de pruebas de API. La dependencia privada impide validar aquí la solución completa. En el entorno corporativo ejecutar

```sh
dotnet test tests/Radar.UnitTests/Radar.UnitTests.csproj --filter "FullyQualifiedName~GoogleNewsTests"
```

## Antes de habilitar en QA

- Confirmar con Legal los campos y plazos de retención. Evaluar el mayor volumen de páginas capturadas al revisar URL distintas. No se agregó almacenamiento de versiones completas por aparición.
- Actualizar API y worker juntos. La huella de cobertura pasa a versión 2 para renovar resultados sin procedencia. El historial anterior queda intacto.
- Contrastar HTML, detalle y PDF. El cambio de presentación abarca la evidencia HTML del conector. Verificar costos de clasificación y límites de cobertura con fuentes reales. Las publicaciones fuera del período o del cupo de candidatos no tienen desglose individual de apariciones.
