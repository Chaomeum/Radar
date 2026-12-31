# MOT-04 · T24 · Evidencia de identidad

Base `0d2ca5c`. Implementación `0d6e23c`. No requiere migraciones adicionales sobre T23. Publicar primero la API y luego el portal. Se usa el dato que conservó el conector, también al consultar resultados históricos y en caché.

| Evidencia de cada hallazgo | Interpretación |
|---|---|
| NameOnly | Coincidencia por nombre o alias, incluso con puntuación 100. En FINRA contrastar el número CRD de BrokerCheck. En WBDEBARRED el conector no verificó el RUC. En OFAC consultar la ficha. |
| DocumentMatch | El conector OFAC encontró el documento. Esto por sí solo no certifica la identidad ni prueba que también coincidió el nombre. |
| Insufficient | Falta información para acreditar el cotejo. |
| Sin dato | Fuente fuera de esta evaluación de identidad. |

En `GET /api/v1/screenings/{id}/results`, revisar `subjects[].sources[].result.findings[].identityEvidence`. El código de revisión de la fuente es `VerifyIdentity` si algún candidato requiere verificación y no hay una advertencia prioritaria, por ejemplo una respuesta parcial o un tipo incompatible. La evidencia individual se conserva en esos casos. El RUC del tercero permanece en la cabecera. FINRA y Banco Mundial no devuelven un documento cotejado. No se alteran las puntuaciones, la severidad, las coincidencias ni los registros almacenados.

En monitoreo, un candidato previo sin verificar que desaparece en rondas comparables queda fuera del recuento de resueltos. El detalle informa `UNVERIFIED_CANDIDATE_MISSING`. Si es el único cambio se usa Baseline con la etiqueta «Revisar identidad». Si hay otros cambios se conservan. La falta de cobertura mantiene prioridad. El PDF omite la comparación automática cuando alguna de las fuentes requiere revisión. No se implementó un flujo de aprobación manual ni se modifica el tratamiento de bajas oficiales de T09.

## Validación

- Repetir [T23](mot-02b-piloto-calidad.md) con los ocho casos. El modo exhaustivo recuperó los tres positivos y el falso candidato FINRA. Los cuatro requieren revisión. El falso candidato sigue contando en la precisión, que permanece en 3/4. La columna de homónimos sin aviso cuenta la ausencia del código específico de la fuente.
- Contrastar una empresa con RUC frente a Banco Mundial y un resultado OFAC con evidencia mixta. Verificar que el portal y el PDF distinguen cada fila. Conservar la advertencia de tipo incompatible sin elevar el riesgo.
- Ejecutar en el entorno corporativo `dotnet test tests/Radar.IntegrationTests --filter FullyQualifiedName~MonitoringTests` y verificar dos rondas de OFAC con y sin política previa. Validar también PDF y detalle del mismo caso real autorizado.
- Pasaron 256 controles .NET en proyecto aislado con sustitutos de errores privados y generador auxiliar del PDF, seis controles Python y 55 pruebas del portal de detalle y monitoreo. En el portal completo pasaron 357 de 361. Persisten los cuatro fallos de accesibilidad de NotificationBell. Compilación de producción correcta con 699,18 kB iniciales frente al presupuesto de 650 kB. API completa, SQL y QA corporativos pendientes.
