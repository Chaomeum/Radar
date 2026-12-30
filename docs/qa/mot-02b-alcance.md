# MOT-02B · Alcance de las búsquedas

[Backlog](../backlog-motor.md) · [Inventario filtrable de 75 códigos y 70 requisitos](../alcance-fuentes.xlsx) · Base `2151655`

## Decisión propuesta

Permitir que el analista amplíe la consulta sin cambiar el país real del tercero. Mantener la búsqueda recomendada por defecto. Empezar con FINRA para una empresa peruana y una persona natural peruana. BrokerCheck consulta por nombre y distingue firmas de personas. Verificar identidad, CRD, divulgaciones y homónimos con ejemplos autorizados antes de abrir más fuentes.

El catálogo base tiene 75 códigos. Los 64 activos coinciden exactamente con los códigos del registro .NET. Los 70 requisitos de Centenario se vinculan a 57 códigos distintos en [la matriz inicial](../motor-fuentes.md). Algunos se repiten o cubren solo parte del requisito. La selección efectiva del cliente y la versión de QA siguen pendientes.

## Cuánto cambiaría en Perú

Se presupone que el cliente eligió los 64 códigos activos. Las dos primeras columnas de resultados proceden del planificador actual sin caché. Las últimas son una proyección que relaja solo el filtro de país para el grupo piloto.

| Tercero PE | Planificadas hoy | Omitidas por documento | Adicionales propuestas | Total propuesto |
|---|---:|---:|---:|---:|
| Empresa con RUC válido | 27 | 0 | 13 | 40 |
| Persona natural con DNI | 22 | 0 | 14 | 36 |
| Empresa sin documento | 20 | 7 | 13 | 33 |
| Persona natural sin documento | 20 | 2 | 14 | 34 |

El portal exige documento para enviar. Los casos sin documento sirven para verificar el planificador de forma aislada. Una búsqueda planificada puede fallar, quedar incompleta o no tener coincidencias. Las cifras no representan resultados obtenidos ni el número de fuentes contratadas por Centenario.

## Clasificación de los 75 códigos

| Grupo | Cantidad | Acción |
|---|---:|---|
| Internacional | 15 | Mantener el alcance. AM usa el país para elegir ediciones. GAFI evalúa jurisdicciones y requiere país real y lista vigente. |
| Piloto por nombre | 19 | Probar por tipo admitido y validar homónimos. Tres son peruanas y ya aplican en Perú cuando corresponde. |
| Documento opcional | 21 | Aislar identificadores extranjeros en búsqueda y cotejo antes de ampliar. |
| Documento local obligatorio | 7 | Mantener cinco validaciones de RUC y dos consultas de INDECOPI con DNI o RUC. Verificar emisor y tipo. |
| GOBPE | 1 | Revisar los datos enviados al clasificador configurado antes de ampliar fuera de Perú. |
| FTODELIST | 1 | Resolver T09 antes de ampliar. Una baja histórica puede generar riesgo alto. |
| Inactivas | 11 | Mantener fuera de ejecución. |

**Piloto.** Para ambos tipos en Perú se añadirían CA, FCPA, FINRA, GACETABO, GACETAPA, PANAINHAB, PANAMULTA, PCAOB, SECENF, SIC y VENDATA. Para empresas se añaden FTO y TEL. Para personas se añaden DEA, FBI y SIMEVRL. Para terceros de otros países también son candidatos MINJUSLJ, OEFA y SMV según tipo.

**Identidad.** SECOP, SIRI, INVIMA, PACO y SUPERSOC pueden lanzar una consulta adicional por dígitos. SECOPII, CONTADORES y SIGEP pueden cotejar números en filas recuperadas. En esos ocho casos evitar enviar o atribuir un número extranjero como documento colombiano. Los otros trece códigos del grupo usan listas que pueden comparar documentos normalizados. Revisar también las internacionales que admiten coincidencias por documento, incluidas IAREGALOS e IAVIAJES. No inferir el país emisor de la nacionalidad del tercero.

## Cómo implementar sin perder trazabilidad

1. Calcular en la API un plan por fuente que también alimente la vista previa. Limitar siempre a fuentes activas seleccionadas por el cliente. Separar la jurisdicción de la fuente de la posibilidad de buscar sujetos extranjeros.
2. Ofrecer Recomendada, Exhaustiva y Personalizada. Exhaustiva incluye todo el universo habilitado y explica las exclusiones. Personalizada aplica la misma política al subconjunto elegido. Mantener el tipo compatible y pedir los datos locales que falten. Actualizar sin caché es una decisión independiente.
3. Guardar modalidad, política, fuentes solicitadas y efectivas, datos usados por fuente y motivo de cada omisión sin duplicar identificadores sensibles. Incluir modalidad en la idempotencia y verificar compatibilidad de caché cuando cambien los datos enviados. Comparar alcances en monitoreo antes de inferir cambios.
4. En QA contrastar FINRA y OFAC con un positivo, un negativo y un homónimo por tipo. Probar un número extranjero coincidente con un registro local y un documento ausente. Revisar API, pantalla, PDF y monitoreo. Medir costos, errores y percentil 95 antes de extender el grupo.

## Evidencia y límites

Se extrajeron de las [migraciones](../../src/Radar.Api/Resources/Db/Migration) los registros de alta y cambios de activación, perfil y tipo. Se contrastaron códigos, actividad, tipos y requisitos documentales con el [inventario anterior](../parametros-fuentes.xlsx). En una prueba .NET temporal se resolvió [SourceScraperRegistry](../../src/Radar.Sources/ServiceCollectionExtensions.cs) sin credenciales y se ejecutó [SearchPlanner](../../src/Radar.Api/Screening/SearchPlanner.cs) con país PE, ambos tipos, con y sin documento, y caché vacía. Se verificaron las decisiones por código. No se ejecutaron consultas externas, la API completa ni migraciones en SQL Server.

Puntos de revisión para T18–T23

- [Selección por cliente](../../src/Radar.Api/Screening/SourceSelection.cs), [entrada e idempotencia](../../src/Radar.Api/Screening/ScreeningInput.cs), [formulario](../../web/src/app/pages/new-screening/new-screening-page.ts) y [vista previa](../../web/src/app/entities/source-applicability.ts).
- [FINRA](../../src/Radar.Sources/Sanctions/FinraScraper.cs), [listas](../../src/Radar.Sources/Sanctions/SanctionsScreener.cs), [SECOP](../../src/Radar.Sources/Colombia/SecopScraper.cs), [Socrata](../../src/Radar.Sources/Colombia/SocrataScraper.cs) y [campos por conjunto](../../src/Radar.Sources/Colombia/SocrataDatasets.cs).
- [Clasificador externo](../../src/Radar.Sources/Classification/FoundryRiskClassifier.cs) y [prueba de bajas](mot-01-cobertura.md).
