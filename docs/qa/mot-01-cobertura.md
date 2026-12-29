# MOT-01 · Aplicabilidad, caché y bajas

[Tablero](../backlog-motor.md) · [Primera ronda](mot-01-medios.md) · Pruebas en `904d1e3`

## Evidencia y alcance

Dos ejecuciones aisladas de .NET 10 pasaron 101 casos cada una. El conjunto amplía los 78 anteriores con 14 pruebas existentes del planificador y 9 casos nuevos. Los resultados técnicos registran la conducta actual, incluidos defectos. Reloj de conectores fijo al 2 de enero de 2027, respuestas sintéticas, sin tráfico a proveedores, SQL ni despliegue. No se ejecutaron la solución corporativa ni las pruebas de integración. La API depende de paquetes privados FvIntegrityAi.Chassis ausentes en este entorno.

| Caso | Observado | Falta para aceptar |
|---|---|---|
| T02 | Una empresa PE conserva OFAC internacional y excluye FINRA configurada US con CountryMismatch, incluso si hay caché. Al pasar a US la incluye. | Producto debe confirmar la aplicabilidad de cada fuente para el cliente. No generalizar la restricción territorial. |
| T03 | SUNAT distingue documento ausente e inválido antes de usar la caché. OFAC queda pendiente. | Ejecutar el control existente de fuente inactiva en SourceSelectionTests con la API corporativa. |
| T04 | En el conector INDECOPI, HTTP 503 produce SourceUnavailable, HTML con 200 produce ParseError y una cabecera JSON vacía válida devuelve cero coincidencias. | Verificar el mensaje y la representación en API, portal y PDF con T16. No se midió disponibilidad real. |
| T05 | Si se entrega el mismo ID al planificador, lo acepta con ventanas de 3.650 y 365 días. Sin ID solicita una consulta. | Hipótesis de reutilización incompatible. Ejecutar la prueba de persistencia de esta entrega, los controles de caducidad, resultado parcial y actualización forzada. |
| T09 | Dos tablas sintéticas con la misma empresa y fechas distintas generaron Sanction y High tanto en FTO como en FTODELIST. La fecha de retiro se conserva. Solo la severidad del retiro basta para que RiskLevels.From devuelva High. En medios, una respuesta completa vacía cierra el hallazgo anterior. Una parcial no lo cierra. | Diferenciar la baja acreditada, la vigencia y la ausencia. Verificar también una nueva designación posterior y otros hallazgos activos independientes. |

## Decisiones para las próximas correcciones

1. **MOT-04, requisito 32.** Conservar el retiro como información histórica con fuente y fecha. Una baja por sí sola no debería elevar el riesgo como designación vigente. Acordar su peso histórico con el responsable funcional. No borrar automáticamente una alerta de otro programa o de otra entidad homónima.
2. **MOT-03.** La diferencia de conjuntos indica ausencia. Exigir evidencia del cambio de estado para informar una baja oficial. Probar junto con T06, T07 y T12.
3. **MOT-02.** Revisar la compatibilidad de período y reglas en la selección de caché. ScreeningService filtra por sujeto, fuente, expiración y parcialidad. SearchResultsIngestor hace expirar inmediatamente un resultado parcial. La prueba unitaria entrega el ID directamente y no demuestra por sí sola qué ID devolverá SQL. La nueva prueba de integración simula el resultado histórico modificando solo el payload del registro de prueba.

## Reproducción corporativa

Desde la raíz con las dependencias corporativas disponibles y contenedores de prueba para la segunda orden.

```sh
dotnet test tests/Radar.UnitTests/Radar.UnitTests.csproj --filter "FullyQualifiedName~SearchPlannerTests|FullyQualifiedName~SourceCoverageTests|FullyQualifiedName~SourceSelectionTests|FullyQualifiedName~IndecopiTests"
dotnet test tests/Radar.IntegrationTests/Radar.IntegrationTests.csproj --filter "FullyQualifiedName~PartialResultReuseTests|FullyQualifiedName~PreviousResultAttachmentTests"
```

[Planificador](../../tests/Radar.UnitTests/Screening/SearchPlannerTests.cs) · [Conectores y comparación](../../tests/Radar.UnitTests/Sources/SourceCoverageTests.cs) · [Caché con SQL](../../tests/Radar.IntegrationTests/Screening/PreviousResultAttachmentTests.cs)

Al corregir el motor, sustituir las expectativas de caracterización afectadas por las de aceptación y conservar los controles positivos. Registrar SHA, versión de QA y evidencia autorizada en la bitácora.
