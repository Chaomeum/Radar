# MOT-02 y MOT-03 · Cobertura de noticias

[Backlog](../backlog-motor.md) · Base `f235d6a` · Corrección `768e4f5` · Rama `fix/source-coverage`

## Regla adoptada

Una búsqueda de noticias devuelve una muestra. La ausencia de una noticia, incluso con igual período y sin errores, no demuestra que el caso se haya resuelto. El monitoreo deja de emitir cierres automáticos por ausencia para AM. Conserva altas, aumentos de severidad y las reglas de las demás fuentes. Si no hay otro cambio registrable, el resultado de la comparación es Unchanged. El riesgo de la consulta sigue reflejando únicamente sus hallazgos actuales.

| Caso | Resultado en pruebas aisladas |
|---|---|
| T06 | Al pasar de 3.650 a 365 días el monitoreo emite cero cierres. El PDF automático omite la comparación e indica que cambió el período. Si falta el período histórico también pide revisión. |
| T07 | Los tres límites mantienen el alta nueva sin cerrar el hecho desplazado. La vista de fuente reconoce tanto el indicador agregado como cualquier contador positivo. |
| T08 | Una ventana fallida conserva la señal de parcialidad y el alta nueva. |
| T09 | La ausencia en una respuesta completa de AM tampoco genera cierre. La clasificación de FTODELIST sigue pendiente. |
| T12 | Cambiar la URL representativa deja de generar cierre. Puede seguir generando un alta. Queda pendiente la identidad de publicaciones y hechos en MOT-05. |
| T16 | El PDF automático usa para medios la misma huella que el monitoreo. Un cambio de título con igual URL, fecha e identidad no crea un alta. Si falta una huella anterior, el PDF pide revisión y omite la comparación global, manteniendo visibles los hallazgos actuales. |

Los avisos históricos se calculan en el PDF que recibe ambas búsquedas. El detalle individual del portal no recibe la comparación histórica. No se modifican datos previos, estados almacenados, contratos ni migraciones. La nueva regla tampoco arrastra automáticamente hallazgos históricos al riesgo actual.

## Verificación

Antes de la corrección fallaron 18 de 134 pruebas .NET del conjunto aislado. Después pasaron las 134 y un nuevo control de edición de título. Otras 33 pruebas del detalle de Angular pasaron. Un ejemplo sintético adicional renderizado con el generador real mostró «No concluyente» y la explicación del cambio de período, sin sección de cambios. Esta verificación no incluye persistencia, credenciales corporativas ni fuentes reales.

Para repetir los controles en la solución corporativa desde la raíz con dependencias restauradas, ejecutar lo siguiente.

```sh
dotnet test tests/Radar.UnitTests/Radar.UnitTests.csproj --filter "FullyQualifiedName~FindingsDiffTests|FullyQualifiedName~GoogleNewsTests|FullyQualifiedName~SourceCoverageTests|FullyQualifiedName~ScreeningReportBuilderTests"
cd web
pnpm exec ng test --watch=false --include='src/app/pages/screening-detail/*.spec.ts'
```

## Pendientes

- T05. Validar con SQL la compatibilidad de caché al cambiar período o política. No asumir que esta corrección invalida resultados anteriores.
- T16. Contrastar API, detalle, PDF e historial con las mismas ejecuciones de QA. Revisar la comunicación de ausencia sin cierre en el historial.
- T12 y T13. Preservar réplicas y distinguir hechos de título idéntico antes de cambiar la identificación del acontecimiento.
