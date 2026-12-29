# MOT-01 · Medios y monitoreo

[Tablero](../backlog-motor.md) · [Pruebas](../../tests/Radar.UnitTests/Sources/AdverseMedia/GoogleNewsTests.Monitoring.cs) · Commit de pruebas `50b8471`

## Referencia de MOT-00

El responsable confirmó la versión corporativa `90b376b`. El código probado incluye la integración `93b0bb1` y parte de `509703c`. Pendientes de QA el SHA desplegado, la aplicación de la migración de ventanas, los límites efectivos, TTL de caché, las fuentes habilitadas por aplicación, el clasificador y la versión de reglas. Registrar solo configuración no sensible.

## Evidencia

71 pruebas de referencia y 7 casos nuevos pasaron en el conjunto aislado de .NET 10. Los casos de caracterización afirman el resultado **observado**. Cinco de los siete reproducen anomalías. Convertir esas expectativas en controles de regresión al corregir MOT-03 y MOT-05. El recuento anterior de 78 de la integración incluía pruebas auxiliares ajenas al filtro actual.

| Control | Condición | Observación | Aceptación funcional |
|---|---|---|---|
| T01 | Cuatro títulos distintos empatados, límites 3/2/1, orden invertido | Misma selección, hallazgo y severidad, cero cambios | Cumple en este caso. Ver T12 para títulos iguales |
| T06 | Misma publicación de hace tres años, período de 3.650 a 365 días | Un cierre sin evidencia de resolución | Falla |
| T07a | 60 a 61 artículos, demás límites a 100 | Un artículo fuera del límite, un alta y un cierre | Falla |
| T07b | 30 a 31 artículos, límite de clasificación 30, demás a 100 | Una clasificación omitida, un alta y un cierre | Falla |
| T07c | 20 a 21 hechos, límite de hallazgos 20, demás a 100 | Un hecho omitido, un alta y un cierre | Falla |
| T08 | Ventana antigua devuelve 503 en ambas variantes de Google, dos de ocho consultas | Resultado parcial, un alta, cero cierres | Cumple en la comparación aislada |
| T12 | Siete apariciones, cinco URL, mismo título y fecha. Invertir el orden | Un artículo y un hecho con cinco URL en ambos casos. Cambia la URL representativa, un alta y un cierre, misma severidad | Falla. Faltan rectificación, retención y PDF |

## Cómo reproducir

En un entorno con las dependencias corporativas restauradas, desde la raíz, ejecutar los siete casos con el proyecto oficial.

```sh
dotnet test tests/Radar.UnitTests/Radar.UnitTests.csproj --filter "FullyQualifiedName~GoogleNewsTests.t01_|FullyQualifiedName~GoogleNewsTests.t06_|FullyQualifiedName~GoogleNewsTests.t07_|FullyQualifiedName~GoogleNewsTests.t08_|FullyQualifiedName~GoogleNewsTests.t12_"
```

En la nube se ejecutó un proyecto aislado con filtro `FullyQualifiedName~Radar.UnitTests`, referencias a Radar.Sources y Radar.Contracts y archivos de monitoreo del repositorio. Se leyó el recurso SQL de la taxonomía desde el ensamblado de pruebas. Los siete casos usan una categoría sintética explícita, reloj fijo a 2027-01-02 12:00 UTC, empresa ficticia PE, texto completo desactivado y RSS simulado. Las dos corridas se comparan con FindingFingerprint y FindingsDiff reales. El adaptador de prueba reproduce la proyección de MonitoringRunFinalizer sin ejecutar SQL. Quedan fuera caché, persistencia, API, portal, PDF y proveedores en vivo.

## Siguiente cambio

1. MOT-02 y MOT-03. Propagar alcance temporal y límites hasta la comparación. Los contadores de recorte y la parcialidad por error son señales distintas. Verificar qué se puede comparar por hallazgo, incluyendo registros antiguos sin metadatos. Conservar nuevas alertas y evitar resolver por simple ausencia. Probar también una baja oficial confirmada.
2. MOT-05. Conservar la procedencia de cada publicación autorizada. Evaluar el conjunto de referencias al comparar hechos sin depender de la primera URL. Incluir un control negativo con dos hechos distintos de título idéntico antes de elegir la regla.
3. T16. Contrastar la proyección con la persistencia real, el detalle de API, el portal y el PDF en QA.
