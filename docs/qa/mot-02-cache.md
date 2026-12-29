# MOT-02 · T05 · Reutilización de noticias

Cambio `1e13de0` sobre `d7938a7`. Estado parcial. Falta comprobar persistencia y ejecución en QA.

Una consulta de 365 días podía dar por válido un resultado vigente de 3650 días. La fecha de vencimiento por sí sola no garantiza que ambas consultas pidan lo mismo.

## Regla

El conector AM guarda en `coverageKey` una huella de la configuración del catálogo y la taxonomía recibida. La API compara la huella del candidato vigente con la que calcula hoy para el mismo sujeto, fuente y versión de esquema. El orden de las propiedades de primer nivel es irrelevante. Se conserva el orden de las listas.

| Condición | Decisión esperada |
| --- | --- |
| Misma configuración y taxonomía, resultado completo y vigente | Reutilizar el resultado |
| Cambio de período, límites, proveedores o taxonomía | Consultar AM de nuevo |
| Sin huella compatible, JSON ilegible, sin confirmación de integridad, parcial o con recortes registrados | Consultar AM de nuevo |
| Actualización forzada | Ejecutar la búsqueda aunque la huella coincida |
| OFAC con resultado vigente y AM incompatible | Mantener la decisión de OFAC independiente |

## Evidencia local

Antes de implementar la huella, la prueba del conector falló al leer el campo ausente. Después pasaron las 147 pruebas .NET del conjunto aislado, sin omisiones. Una prueba usa respuestas simuladas de noticias, serializa la salida del conector y verifica que el planificador la acepta. Se compilaron los proyectos de contratos y fuentes junto con una selección de código y pruebas. La dependencia privada FvIntegrityAi.Chassis impidió validar la API completa y la integración SQL en este entorno.

## Validación corporativa pendiente

Con las dependencias privadas y la base de pruebas disponibles, ejecutar desde la raíz

```sh
dotnet test tests/Radar.IntegrationTests/Radar.IntegrationTests.csproj --filter "FullyQualifiedName~PreviousResultAttachmentTests|FullyQualifiedName~PartialResultReuseTests"
```

En T05 comprobar el identificador del resultado, `from_cache` y la presencia de una solicitud en la bandeja de salida. Con catálogo de 365 días solo debe reutilizarse el caso de 365 días con huella compatible. Los casos de 3650 días y legado deben generar una solicitud. Forzar la actualización en los tres. Para T16 registrar versión de API y worker, origen y fecha en detalle, reporte e historial.

## Operación

Actualizar el worker y la API de forma coordinada. Los resultados antiguos siguen disponibles como historial. Mientras falte la huella o se alcancen límites repetidamente, pueden aumentar las consultas externas. Medir volumen y latencia. Para validar un candidato AM la API carga la taxonomía y lee el contenido de ese resultado.

La versión 1 cubre entradas del catálogo. Cambios externos, por ejemplo el modelo configurado en el despliegue, pueden requerir invalidar la caché. Incrementar la versión de la huella al cambiar valores implícitos o su interpretación. La reutilización interna de clasificaciones por artículo y el tratamiento de noticias repetidas quedan fuera de T05.
