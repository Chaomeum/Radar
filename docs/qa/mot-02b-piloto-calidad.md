# T23 · Comparación de modalidades

Versión `dc24801`. Ocho casos sintéticos de Perú, dos fuentes y tres modalidades. Se ejecutaron el selector, el planificador, la preparación del sujeto y los conectores reales con HTTP simulado. La configuración usa los valores predeterminados de los conectores. El ejercicio no accede a proveedores, SQL ni QA. La taxonomía de medios adversos no interviene.

| Modo | Consultas | Positivos recuperados | Falsos candidatos | Precisión de candidatos | Fallos simulados |
|---|---:|---:|---:|---:|---:|
| Recomendada | 8 | 2 de 3 | 0 | 2 de 2 | 0 |
| Exhaustiva | 16 | 3 de 3 | 1 | 3 de 4 | 1 |
| Personalizada, solo FINRA | 8 | 1 de 3 | 1 | 1 de 2 | 1 |

La recomendada excluyó FINRA por país. La personalizada dejó fuera los dos positivos OFAC por selección. La exhaustiva duplicó las consultas frente a la recomendada en este catálogo. Eso no permite estimar costos reales. Las etiquetas representan casos de control elegidos deliberadamente, sin muestreo de clientes. Con tres positivos, un solo caso cambia la sensibilidad global en 33,3 puntos porcentuales.

**Hallazgo prioritario.** Las empresas sintéticas `foreign` y `homonym` tienen el mismo nombre y distintos identificadores. Solo la primera corresponde al registro de FINRA. La consulta extranjera omite ambos identificadores peruanos por diseño. FINRA devuelve en los dos casos el registro con divulgaciones y el conector genera un hallazgo por similitud de nombre. La prueba registra el falso candidato sin exigir que persista en versiones futuras. Antes de ampliar el piloto, validar con Cumplimiento cómo indicar identidad pendiente en el detalle y PDF y qué evidencia permite confirmarla. No se modificó el riesgo.

OFAC recuperó un nombre exacto y un alias. Para una empresa con el nombre de una persona emitió la advertencia sin hallazgo. Los controles restantes cubren una empresa sin divulgaciones, un nombre ajeno y un HTTP 503 simulado. El fallo nunca cuenta como negativo concluyente.

## Reproducción local

Desde la raíz en PowerShell, con las dependencias corporativas y Python 3.10 o superior.

```powershell
$env:RADAR_T23_EXPORT = Join-Path $env:TEMP 'radar-t23.json'
dotnet test tests/Radar.UnitTests --filter FullyQualifiedName~ScopePilotTests
if ($LASTEXITCODE -ne 0) { throw 'Falló el piloto' }
python scripts/qa/scope_pilot.py $env:RADAR_T23_EXPORT (Join-Path $env:TEMP 'radar-t23.csv')
Remove-Item Env:RADAR_T23_EXPORT
python -B -m unittest discover -s scripts/qa
```

En el entorno aislado pasaron 251 controles .NET con sustitutos de errores privados y controles auxiliares, además de seis pruebas Python. Se verificó la igualdad de las 48 observaciones en dos ejecuciones. Aprobar las pruebas verifica el funcionamiento del control, no acredita que los falsos positivos sean aceptables.

## Medición corporativa pendiente

1. Congelar versión, selección autorizada del cliente, configuración, taxonomía y fecha. Seleccionar casos etiquetados por un revisor independiente. Usar códigos de caso opacos distintos para cada repetición. Registrar las incidencias y referencias de evidencia solo en el entorno autorizado.
2. Para cada caso, ejecutar los tres modos con el mismo sujeto y aplicación. Separar la serie de consultas nuevas de la de caché. Mantener fija la selección personalizada entre casos. Exportar los JSON finales de detalle y resultados de cada búsqueda.
3. Crear un arreglo JSON local con un objeto por ejecución. Cada objeto lleva `caseId`, `expected` (mapa de código de fuente a `positive`, `negative`, `homonym` o `warning` para el mismo universo en los tres modos), `detail` y `results` (respuestas completas de GET de la búsqueda y de GET de sus resultados). El campo opcional `costs` contiene importes numéricos por fuente en una única moneda, acumulando reintentos. Usar cero solo cuando esté documentado. Ver un ejemplo de estructura en [test_scope_pilot.py](../../scripts/qa/test_scope_pilot.py). No subir capturas al repositorio.
4. Ejecutar `python scripts/qa/scope_pilot.py --api capturas.json resumen.csv`. Revisar el tamaño de la muestra y la cobertura de las duraciones. Repetir con suficientes casos y consultas por proveedor antes de tomar decisiones.

La unidad es el par caso–fuente. Una respuesta con coincidencias se considera un candidato incluso si tiene revisión pendiente. La precisión divide candidatos en pares positivos entre todos los pares con candidatos. La sensibilidad global divide pares positivos recuperados entre todos los positivos etiquetados, incluidos los excluidos, omitidos o fallidos. Las columnas de omisiones, parciales y límites explican pérdidas. Las etiquetas a nivel de par no verifican la identidad de cada hallazgo individual ni el rol de una persona en una noticia. Revisar esos detalles por separado.

La mediana y el p95 de rango más próximo usan `durationMs` disponible en ejecuciones completadas, fallidas o expiradas sin caché. El total agrupa duraciones por fuente, no mide tiempo de extremo a extremo. El costo queda vacío si alguna de esas ejecuciones carece de importe. Las métricas sin denominador quedan vacías. Quedan pendientes medir tiempos, costo, fallos reales y estabilidad con las fuentes habilitadas de Centenario.
