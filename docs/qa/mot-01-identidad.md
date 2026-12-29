# MOT-01 · Identidad, roles y coherencia del reporte

[Tablero](../backlog-motor.md) · [Medios](mot-01-medios.md) · [Cobertura](mot-01-cobertura.md) · Pruebas en `b6bedce`

## Resultado por caso

Las expectativas de caracterización describen lo observado. Las que reproducen defectos deberán cambiar al corregirlos. Los ejemplos son sintéticos y no miden la frecuencia de errores en producción.

| Caso | Observado | Próxima validación |
|---|---|---|
| T09 | La tabla de bajas produce severidad alta incluso si se evalúa sola. Con designación anterior o posterior el agregado sigue alto. | Comprobar con dos programas independientes que una baja nunca borre otra sanción vigente. |
| T10 | El alias de la persona coincide en OFAC. La empresa homónima recibe advertencia sin hallazgo ni incremento por esa fuente. | Validar los programas Non-SDN por separado. |
| T11 | Banco Mundial encuentra la empresa por nombre exacto con severidad alta. El RUC aportado no figura en la URL de descarga ni en MatchedDocument. Una persona homónima queda fuera. | Revisar qué evidencia adicional exige producto para confirmar identidad. |
| T12 | Titulares de condena y posterior absolución para el mismo caso producen dos hallazgos. La absolución añade uno bajo. | Conservar ambas versiones, vincular la rectificación y revisar el estado más reciente. |
| T13 | Dos artículos con el mismo título, horas distintas y empresas diferentes en la descripción se reducen a un artículo. Al invertir el orden, el resultado pasa de un hallazgo a cero. | Conservar cada publicación antes de clasificar. No usar solo el título como identidad. |
| T14 | Ver tabla de roles. | Acordar cómo tratar negación, denuncia y absolución, y qué casos remitir a revisión. |
| T15 | ONU conserva fecha y referencia al buscar por alias y descarta el tipo incompatible. SUNAT distingue RUC válido e inválido y diferencia activo/habido de no habido en el mapeo. | Falta consulta autorizada y validación de vigencia. |
| T15 | GAFI devuelve tipo Sanction para el país, con severidad alta o media según la lista. País ausente y país fuera de lista producen cero hallazgos sin parcialidad en el conector. | Separar riesgo territorial y sanción individual. Comprobar si la API permite país ausente y exigir motivo si falta. |
| T16 | Se serializó la vista de fuente, se evaluó la comparación y se generaron bytes de PDF. El portal se probó aparte con respuestas simuladas. | Falta la ejecución completa desde la API con persistencia y la inspección del PDF de esa misma ejecución. |

## T14 · Taxonomía local

Empresa ficticia, término fijo «narcotráfico», categoría de prueba alta, solo titular y reloj fijo. Son controles de lenguaje específicos. No se usó Foundry.

| Expresión del titular | Rol devuelto | Hallazgo |
|---|---|---|
| denuncia | Accused | Alto, atribución incorrecta |
| es víctima de | Victim | Ninguno |
| es investigada por | Investigated | Alto |
| es acusada de | Accused | Alto |
| fue condenada por | Sentenced | Alto |
| fue absuelta de | Mentioned | Bajo, atribución incorrecta |

## T16 · Contraste con la primera ronda

| Cambio | Vista de fuente y modelo de PDF | Monitoreo |
|---|---|---|
| T04 · INDECOPI sin resultado | MissingResult, se omite comparación | Una fuente sin respuesta no acredita resolución |
| T06 · Se acorta el período | Sin aviso, un cierre | Un cierre |
| T07 · Se supera un límite | ProcessingLimit, se omite comparación | Un cierre por desplazamiento |
| T08 · Ventana fallida | PartialResult, se omite comparación | Conserva la alerta anterior y permite altas |
| T12 · Solo cambia la URL representativa | Sin diferencias | Un alta y un cierre |

El reporte usa nombre de fuente, tipo, nombre y documento del sujeto y descripción. El monitoreo incluye la fecha y la URL cuando existe. Antes de unificar los criterios, probar tanto réplicas como hechos diferentes con el mismo título. Priorizar MOT-02 y MOT-03 para evitar cierres sin evidencia.

## Verificación

123 pruebas .NET en el conjunto aislado, 22 más que en la ronda anterior. 33 pruebas del detalle del portal en cuatro archivos. Todas pasaron técnicamente. Los 16 escenarios del tablero tienen alguna evidencia, con aceptación pendiente en varios de ellos. La aplicación completa requiere las dependencias privadas. No se consultaron fuentes reales.

Comandos para repetir el subconjunto en la solución corporativa con dependencias restauradas, desde la raíz.

```sh
dotnet test tests/Radar.UnitTests/Radar.UnitTests.csproj --filter "FullyQualifiedName~OfacScreeningTests|FullyQualifiedName~SourceCoverageTests|FullyQualifiedName~GoogleNewsTests|FullyQualifiedName~ScreeningReportBuilderTests"
cd web
pnpm exec ng test --watch=false --include='src/app/pages/screening-detail/*.spec.ts'
```
