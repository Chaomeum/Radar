# Radar · Backlog de consolidación del motor

**Objetivo.** Poder justificar qué se consultó, a quién corresponde la evidencia, cómo se clasificó y qué limitaciones tuvo cada investigación. La prioridad es la fiabilidad del motor. Los ajustes visuales se limitan a reflejar estos cambios.

**Próxima sesión.** Validar [T18–T20](qa/mot-02b-piloto.md) con migración y API corporativa. Validar [T21](qa/mot-02b-cobertura.md) y [T22](qa/mot-02b-monitoreo.md) con SQL y la migración de política. Validar [T24](qa/mot-04-identidad.md) con Cumplimiento y SQL y completar [T23](qa/mot-02b-piloto-calidad.md) con capturas corporativas, latencia y costos. Mantener T09 antes de ampliar FTODELIST, T05 en SQL, T12 y T14 con casos etiquetados, T16, versión de QA y retención con Legal.

- [Tablero](#tablero) · [Pruebas](#pruebas) · [Medición](#medición) · [Bitácora](#bitácora)
- [Matriz de 70 requisitos y controles por fuente](motor-fuentes.md) · [Arquitectura de búsqueda](arquitectura/busqueda.md)
- [Backlog de auditoría](audit/backlog.md) · [Plan de arquitectura](arquitectura/auditoria/08-plan-migracion.md). Los identificadores MOT organizan trabajo de producto y no cierran los WP de auditoría.

## Punto de partida

- El ZIP corporativo `90b376b` se importó en `3a27852` y se integró en `93b0bb1`. Se verificaron 1.222 archivos originales. La integración añade cambios propios en 51 archivos respecto del ZIP. Versión corporativa confirmada por el responsable en `90b376b`. QA pendiente.
- En la integración pasaron 78 pruebas aisladas. Quedan pendientes la solución completa con dependencias privadas, las pruebas de integración y la validación contra QA.
- Radar ya registra exclusiones por país y tipo. Hay que validar su pertinencia. La fuente habilitada, la caché, el tipo de sujeto y los parámetros efectivos pueden cambiar el resultado.
- La migración de medios cambia el valor inicial de 3.650 a 365 días si seguía en 3.650. Google usa por defecto ventanas de 92 días. Registrar valores efectivos antes de comparar ejecuciones.
- **Corrección parcial.** [MOT-02 y MOT-03](qa/mot-02-cobertura.md) evitan cierres automáticos por ausencia en medios. El cambio de URL representativa aún puede causar altas adicionales.

## Tablero

P0 protege la validez de las conclusiones. P1 cubre identidad, evidencia y validación de fuentes. P2 compara alternativas de clasificación. Los responsables y los plazos son propuestas.

| ID | Entrega | Depende de | Controles | Estado | PR o evidencia |
|---|---|---|---|---|---|
| MOT-00 · P0 | Base de referencia | — | Configuración | En curso | [50b8471](qa/mot-01-medios.md) |
| MOT-01 · P0 | Pruebas reproducibles | 00 para cerrar | T01–T16 | En curso | [Identidad y reporte](qa/mot-01-identidad.md) · [Medios](qa/mot-01-medios.md) y [cobertura](qa/mot-01-cobertura.md) |
| MOT-02 · P0 | Cobertura por fuente | 01 | T02–T05, T16 | En curso | [768e4f5](qa/mot-02-cobertura.md) y [1e13de0](qa/mot-02-cache.md) |
| MOT-02B · P0 | Alcance configurable por fuente | T02 y T03 | T17–T23 | En curso | [Auditoría](qa/mot-02b-alcance.md) · [Excel](alcance-fuentes.xlsx) · [Piloto](qa/mot-02b-piloto.md) |
| MOT-03 · P0 | Comparabilidad en monitoreo | 02 | T06–T09, T16 | En curso | [768e4f5](qa/mot-02-cobertura.md) |
| MOT-04 · P1 | Identidad y riesgo | 01 | T10, T11, T14, T24 | En curso | [c91bd91](qa/mot-04-contexto.md) |
| MOT-05 · P1 | Publicaciones y acontecimientos | 02 y retención | T01, T07, T12, T13 | En curso | [d302372](qa/mot-05-apariciones.md) y [c91bd91](qa/mot-04-contexto.md) |
| MOT-06 · P1 | Piloto de siete fuentes | 02B, 03, 04, 05 | T01–T23 | Pendiente | — |
| MOT-07 · P1 | Extensión a 70 requisitos | 06 para extender | Matriz 01–70 | Pendiente | — |
| MOT-08 · P2 | Evaluar Foundry | 01, 05 y autorización | T14 y muestra revisada | Pendiente | — |

### Secuencia tentativa

| Semana | Entrega prevista | Rama sugerida |
|---|---|---|
| 1 | Referencia, pruebas y defectos reproducibles | `test/engine-characterization` |
| 2 | Cobertura y caché | `fix/source-coverage` |
| 3 | Monitoreo e identidad, en cambios independientes | `fix/monitoring-comparability`, `fix/identity-resolution` |
| 4 | Publicaciones, procedencia y evidencia | `feat/am-evidence-preservation` |
| 5 | Piloto de siete fuentes | `test/source-certification` |
| 6 | Regresión y comparación de clasificadores si está autorizada | `test/classifier-evaluation` |

La certificación completa de los 70 requisitos se estima después del piloto. La [malla societaria](adr/0016-malla-societaria.md) sigue como propuesta independiente.

### MOT-00 · Base de referencia

**Desarrollo corporativo.** Comparar el HEAD corporativo con 90b376b y registrar el SHA de QA, migraciones y configuración efectiva por cliente. Separar la integración existente de las mejoras futuras.

**Aceptación.** Diferencias revisadas o incorporadas en una rama. Registrar commit, fecha, ventana, límites, fuentes habilitadas y clasificador sin guardar secretos.

### MOT-01 · Pruebas reproducibles

**Desarrollo y QA.** Tras 00, reutilizar SearchPlannerTests, FindingsDiffTests y GoogleNewsTests. Fijar reloj, respuestas, país, taxonomía y orden. Ejecutar con y sin caché.

**Aceptación.** Cada prueba tiene expectativa independiente y resultado observado. Registrar cualquier divergencia como incidencia antes de tocar lógica.

### MOT-02 · Cobertura por fuente

**Backend y producto.** Tras 01, distinguir error, omisión, exclusión, caché, límites y respuesta vacía válida. Definir qué evidencia permite afirmar ausencia de coincidencias.

**Aceptación.** En las pruebas, toda fuente del alcance tiene estado y motivo. Ningún fallo se presenta como búsqueda limpia. API, pantalla y PDF coinciden.

### MOT-02B · Alcance configurable por fuente

**Producto, backend y QA.** Permitir ampliar la consulta cuando el país del tercero difiera del territorio de la fuente. Conservar el modo recomendado por defecto y validar una modalidad exhaustiva y otra personalizada. El [inventario de T17](qa/mot-02b-alcance.md) distingue candidatos por nombre, documentos locales, restricciones de identidad e inactivas.

**Aceptación.** El plan previo y la ejecución coinciden por código y motivo. Cada consulta respeta los permisos del cliente, los tipos admitidos y los documentos compatibles. Una exclusión no se presenta como ausencia de coincidencias. El historial conserva el alcance.

### MOT-03 · Comparabilidad en monitoreo

**Backend y QA.** Tras 02, comparar fechas, alcance, límites y versión de reglas en MonitoringRunFinalizer y FindingsDiff. Tratar registros históricos sin datos suficientes como inciertos.

**Aceptación.** No cerrar hallazgos por pérdida de cobertura. Diferenciar ausencia en consulta comparable de levantamiento acreditado. Conservar nuevos hallazgos incluso en resultados parciales.

### MOT-04 · Identidad y riesgo

**Backend y especialista.** Tras 01, revisar OFAC y Banco Mundial. Separar candidato, identidad sustentada, conflicto y revisión. Mantener severidad máxima hasta validar otra política.

**Aceptación.** Positivos detectados y homónimos sin sanción atribuida. La advertencia de tipo no altera riesgo. Cada severidad se explica con evidencia.

### MOT-05 · Publicaciones y acontecimientos

**Backend, reportes y Legal.** Tras 02, acordar retención y campos permitidos. Registrar procedencia antes de fusionar títulos o URL. Habilitar agrupación reversible en el reporte.

**Aceptación.** Se pueden reconstruir las apariciones autorizadas y distinguir réplicas de hechos diferentes. Las réplicas por sí solas no aumentan riesgo.

### MOT-06 · Piloto de siete fuentes

**QA y responsable funcional.** Tras 03–05, verificar ONU, OFAC SDN, GAFI, SUNAT, INDECOPI, Banco Mundial y medios. Contrastar respuestas autorizadas con referencias fechadas.

**Aceptación.** Cada prueba crítica aprobada y documentada. Separar disponibilidad, precisión y cobertura. Un fallo crítico impide aprobar la fuente.

### MOT-07 · Extensión a 70 requisitos

**Producto y QA.** Usar Cobertura y Aceptación como inventario preliminar. Confirmar ámbito, acceso, datos, equivalencias y obligatoriedad por fila con Centenario.

**Aceptación.** Cada requisito se acredita en QA o queda pendiente con responsable. Cualquier reducción de alcance requiere acuerdo explícito.

### MOT-08 · Evaluar Foundry

**Especialista y Legal.** Con autorización, comparar clasificador local y Foundry usando los mismos artículos, separados por hecho y sujeto. Evaluar coste y duración.

**Aceptación.** Registrar errores de rol, omisiones y abstenciones por versión. Aprobar el cambio solo con umbrales acordados antes de la prueba.

## Decisiones de producto

- **Medios.** Conservar las réplicas y su procedencia dentro de los permisos de uso. Diferenciar recuperación, publicación, acontecimiento y hallazgo. Revisar la colección por edición, `NewsDeduplicator`, `FactGroups` y la evidencia del reporte. Permitir inspección individual y agrupación reversible. Evitar que la frecuencia por sí sola agrave el riesgo.
- **Identidad.** Una empresa homónima de una persona de OFAC requiere advertencia de tipo sin atribuirle la sanción ni cambiar su riesgo. El RUC de entrada solo acredita coincidencia documental si existe cotejo verificable en la fuente. Mantener inicialmente la máxima severidad y medir por separado identidad, rol y cobertura.
- **Cobertura.** Separar coincidencias, vacío válido, exclusión justificada, datos insuficientes, indisponibilidad, parcialidad, límites y revisión. Registrar caché y antigüedad por separado. Los estados pueden coexistir.
- **Privacidad.** Dar seguimiento a los hallazgos críticos de la auditoría sobre credenciales, registros, finalidad y acceso. Verificar WP-31, D-8 y D-9 antes de transferir o conservar datos. Usar casos sintéticos. Mantener pendiente la evaluación externa si falta autorización.

## Pruebas

Los ID T01–T16 corresponden a la hoja «Pruebas motor» del plan inicial. Las expectativas son criterios propuestos. Para cada defecto conservar la reproducción previa al cambio y repetirla después de corregirlo.

| Caso | Preparación y acción | Resultado esperado | Componente | Estado | Evidencia |
|---|---|---|---|---|---|
| T01 · P0 | Ejecutar una búsqueda dos veces con respuestas congeladas y reloj fijo. Invertir el orden de artículos empatados. | Mismos candidatos seleccionados, hallazgos y riesgo. Registrar cualquier dependencia de orden. | AdverseMediaScraper | Parcial, ver T12 | [50b8471](qa/mot-01-medios.md) |
| T02 · P0 | Buscar empresa PE en una fuente internacional y una de EE. UU. con criterios territoriales distintos. | Contrastar plan y exclusiones con la política aprobada por fuente. No asumir que todas las listas extranjeras aplican. | SearchPlanner | Política pendiente | [904d1e3](qa/mot-01-cobertura.md) |
| T03 · P0 | Solicitar una fuente desactivada, luego una activa que requiere RUC con documento inválido. | Diferenciar rechazo de configuración y omisión por dato inválido. Ninguno equivale a cero coincidencias. | SourceSelection y SearchPlanner | Parcial | [904d1e3](qa/mot-01-cobertura.md) |
| T04 · P0 | Simular INDECOPI caído, HTML inesperado y una respuesta válida vacía. | Solo la última puede indicar ausencia de coincidencias. Verificar mensaje, resumen y PDF. | IndecopiScraper | Pasa conector | [904d1e3](qa/mot-01-cobertura.md) |
| T05 · P0 | Repetir con caché vigente, resultado parcial previo, actualización forzada y cambio de ventana. | Identificar procedencia y fecha. Evitar reutilizar respuestas parciales o incompatibles como cobertura vigente. | ScreeningService | Pasa aislada, falta SQL | [1e13de0](qa/mot-02-cache.md) |
| T06 · P0 | Incluir un hecho de hace tres años en 3650 días y repetir con 365 días sin ese hecho. | Registrar fuera del periodo. No marcarlo resuelto. Mantener visible la evidencia histórica autorizada. | FindingsDiff | Pasa aislada | [768e4f5](qa/mot-02-cobertura.md) |
| T07 · P0 | Repetir con el mismo periodo. Superar por separado 60 candidatos, 30 clasificaciones y 20 hechos, desplazando un hallazgo anterior. | Indicar el límite afectado. Su ausencia no prueba resolución. Verificar también los valores justo en el límite. | AdverseMediaScraper y FindingsDiff | Pasa aislada | [768e4f5](qa/mot-02-cobertura.md) |
| T08 · P0 | Hacer fallar una de cuatro ventanas de Google y recuperar un hallazgo nuevo en otra. | Informar cobertura parcial, mostrar el nuevo hallazgo y evitar cierres por ausencia. | MonitoringRunFinalizer | Pasa aislada | [50b8471](qa/mot-01-medios.md) |
| T09 · P0 | Comparar una sanción con baja oficial fechada con una noticia que simplemente ya no aparece. | Distinguir levantamiento acreditado de ausencia en consulta posterior. Mostrar motivo y fecha. | Monitoreo y reportes | AM corregido, baja pendiente | [768e4f5](qa/mot-02-cobertura.md) |
| T10 · P1 | Usar ficha sintética OFAC con alias y buscar después una empresa homónima de la persona. | Detectar alias en el caso compatible. Para la empresa mostrar advertencia sin cambiar el riesgo. | OfacScraper | Pasa aislada | [b6bedce](qa/mot-01-identidad.md) |
| T11 · P1 | Probar coincidencia por nombre y tipo en Banco Mundial con RUC aportado únicamente por el usuario. | No indicar que la fuente confirmó el RUC. Documentar nivel de identidad sustentado. | WBDEBARRED | Pasa conector | [b6bedce](qa/mot-01-identidad.md) |
| T12 · P1 | Recuperar siete apariciones de cinco publicaciones sobre un hecho. Incluir URL repetida, títulos idénticos y una rectificación. | Conservar procedencia de las siete, acceso a las cinco y una agrupación revisable. Mostrar la rectificación sin incremento por repetición. | Noticias y reporte | Casos aislados pasan, falta QA | [c91bd91](qa/mot-04-contexto.md) |
| T13 · P1 | Dos artículos con mismo título y fechas cercanas sobre empresas distintas. | Evitar pérdida de una publicación o atribución cruzada. Conservar ambas referencias. | NewsDeduplicator y FactGroups | Pasa aislada, falta QA | [d302372](qa/mot-05-apariciones.md) |
| T14 · P1 | Clasificar denunciante, víctima, investigado, condenado y absuelto con la misma palabra sensible. | Justificar rol y estado procesal. No atribuir delito por mera mención. Remitir ambigüedad a revisión. | Clasificación y RiskLevels | Casos aislados pasan, falta QA | [c91bd91](qa/mot-04-contexto.md) |
| T15 · P1 | Comparar un registro ONU vigente y un homónimo incompatible. Consultar GAFI con país incluido y excluido. Probar SUNAT con RUC válido e inválido. | Verificar alias y referencia ONU, separar riesgo territorial de sanción individual y verificar condición SUNAT sin confundir documento inválido con resultado vacío. | ONU, GAFI y SUNAT | Parcial, revisar GAFI | [b6bedce](qa/mot-01-identidad.md) |
| T16 · P0 | Contrastar respuesta API, detalle, reporte y comparación histórica de los casos 04, 06, 07 y 08. | Mismos estados, motivos y totales explicables en todas las salidas. Conservar evidencia de ejecución y versiones. | Prueba de integración | Parcial, falta QA | [768e4f5](qa/mot-02-cobertura.md) |
| T17 · P0 | Contrastar catálogo, registro y plan PE por tipo con y sin documento. | Clasificar los 75 códigos y cruzarlos con los 70 requisitos. | Catálogo | Base auditada, falta configuración de cliente | [Evidencia](qa/mot-02b-alcance.md) |
| T18 · P0 | Alternar recomendada, exhaustiva y personalizada. | Mantener el valor predeterminado y la selección del cliente. Solicitudes de distinto alcance se distinguen por idempotencia. | API y portal | Pasa aislada, falta QA | [Piloto](qa/mot-02b-piloto.md) |
| T19 · P0 | Incluir FINRA para PE sin alterar país ni tipo. Probar documento extranjero coincidente en Colombia. | Ampliar solo fuentes autorizadas. Evitar consulta y cotejo con documento incompatible. | Planificador y conectores | Pasa aislada, falta QA | [Piloto](qa/mot-02b-piloto.md) |
| T20 · P0 | Previsualizar fuentes con DNI, RUC y datos insuficientes. | Presentar requisitos y omisiones por código antes de ejecutar. | API y portal | Pasa aislada, falta QA | [Piloto](qa/mot-02b-piloto.md) |
| T21 · P0 | Comparar selección, plan, ejecución y resultados. | Conciliar cantidades y motivos en detalle y PDF, incluida caché. | API y reportes | Pasa aislada, falta QA | [3b1e791](qa/mot-02b-cobertura.md) |
| T22 · P0 | Repetir en monitoreo con política o selección distinta. | Guardar alcance y evitar cierres por pérdida de cobertura o reutilización incompatible. | Monitoreo y caché | Pasa aislada, falta QA | [a946ee4](qa/mot-02b-monitoreo.md) |
| T23 · P0 | Comparar modos con positivos, negativos y homónimos. | Medir precisión, omisiones, latencia p95, costo y fallos. Validar antes de ampliar el piloto. | QA | Parcial, homónimo FINRA y QA pendientes | [dc24801](qa/mot-02b-piloto-calidad.md) |
| T24 · P0 | Distinguir evidencia de identidad en FINRA, Banco Mundial y OFAC. | Advertir homónimos sin alterar severidad y sin cerrar candidatos no verificados. | API, portal, PDF y monitoreo | Pasa aislada, falta QA | [0d6e23c](qa/mot-04-identidad.md) |

## Medición

| Control | Cómo verificar |
|---|---|
| Registro por ejecución | Guardar identificador de prueba, versión del motor, política, taxonomía, fecha, configuración, respuesta esperada y observada, incidencia y enlace autorizado. Usar datos sintéticos en desarrollo. |
| Controles críticos | Exigir 100 % de los controles P0 aprobados, cero cierres falsos y cero fallos presentados como resultados limpios en el conjunto de control. Esto no estima el error en producción. |
| Precisión y sensibilidad | Precisión = verdaderos positivos entre positivos atribuidos. Sensibilidad = verdaderos positivos entre positivos conocidos. Separar recuperación, identidad y rol. Informar tamaño, incertidumbre y abstenciones. Sin denominador, marcar sin datos. |
| Disponibilidad y límites | Contar consultas completas, parciales, fallidas, limitadas y reutilizadas. Medir duración mediana y percentil 95 por fuente. Registrar límites por separado de errores, pues pueden coexistir. |
| Despliegue | Revisar migración de ventanas y configuración efectiva, preparar reversión de aplicación y configuración, ejecutar pruebas con dependencias corporativas. La actualización de main puede iniciar QA. No se incluye en este plan una autorización de despliegue. |

Exigir en los controles de aceptación resultados estables con entradas fijas, trazabilidad de cada hallazgo, estados explicados para todas las fuentes del alcance, conservación de todas las apariciones autorizadas y cero atribuciones por tipo incompatible. Registrar también descartes, falsos positivos y negativos. Separar pruebas deterministas de consultas en vivo.

## Bitácora

Actualizar el tablero y los casos afectados al cerrar cada sesión. Usar Pendiente, En curso, Bloqueado, En QA o Cerrado para las entregas. Cerrar con evidencia de sus criterios. Una prueba fallida documentada puede completar la caracterización y dejar abierta la corrección.

| Sesión | Referencia | Hecho y evidencia | Pendiente y siguiente acción |
|---|---|---|---|
| Inicio | `93b0bb1` | Importación verificada y 78 pruebas aisladas previas. Se documentó el plan. | MOT-00 y MOT-01. Obtener versión corporativa y reproducir T06–T08 con respuestas sintéticas. |
| 2026-12-29 · MOT-00/01 | `test/engine-characterization` · `50b8471` | [71 de referencia y 7 nuevas](qa/mot-01-medios.md). Cinco anomalías reproducidas. Sin cambios funcionales. | Desarrollo continúa T02–T05 y T09. QA debe identificar versión y configuración. |
| 2026-12-29 · MOT-01 | `test/engine-characterization` · `904d1e3` | [101 pruebas aisladas](qa/mot-01-cobertura.md). Retiro con severidad alta y ausencia interpretada como resolución. | Desarrollo continúa identidad y rol. QA verifica T03, T05 y T16. Producto revisa ámbito de FINRA y tratamiento histórico de retiros. |
| 2026-12-29 · MOT-01 | `test/engine-characterization` · `b6bedce` | [123 pruebas .NET y 33 del portal](qa/mot-01-identidad.md). Divergencias de comparación y errores de atribución. | Desarrollo inicia MOT-02. QA verifica T03, T05 y T16. Producto revisa retiros, roles y GAFI. |
| 2026-12-29 · MOT-02/03 | `fix/source-coverage` · `768e4f5` | [135 pruebas .NET y 33 del portal](qa/mot-02-cobertura.md). Cero cierres por ausencia de noticias en los controles. | Desarrollo continúa T05 y T16. QA pendiente. |
| 2026-12-29 · MOT-02 | `fix/source-coverage` · `1e13de0` | [147 pruebas .NET aisladas](qa/mot-02-cache.md). AM vuelve a consultar si la cobertura es incompatible. | Validar T05 en SQL y T16 en QA. Desarrollo continúa T12 y T13. |
| 2026-12-29 · MOT-05 | `fix/source-coverage` · `d302372` | [148 pruebas .NET aisladas](qa/mot-05-apariciones.md). Siete apariciones, cinco publicaciones, un hecho. | Desarrollo continúa T12 y T14. Legal revisa retención. |
| 2026-12-30 · MOT-04/05 | `fix/source-coverage` · `c91bd91` | [206 pruebas aisladas .NET y 34 de detalle](qa/mot-04-contexto.md). Denunciante y absolución pasan a revisión. | QA valida casos reales. Cuatro fallos previos de accesibilidad en notificaciones. Desarrollo continúa T09. |
| 2026-12-30 · MOT-02B | `fix/source-coverage` · base `2151655` | [T17](qa/mot-02b-alcance.md). 64 códigos activos con implementación, 11 inactivos. Cuatro escenarios del planificador. | Producto valida alcance de Centenario. Desarrollo continúa T18–T20. |
| 2026-12-30 · MOT-02B | `fix/source-coverage` · `4b9ba1e` y `2766ae4` | [T18–T20](qa/mot-02b-piloto.md). 239 controles .NET aislados y 52 del portal. | Validar migración, API y mensajes en entorno corporativo. Desarrollo continúa T21. |
| 2026-12-30 · MOT-02B | `fix/source-coverage` · `3b1e791` | [T21](qa/mot-02b-cobertura.md). Pasan 242 controles .NET aislados y 36 del detalle. | QA debe validar API y SQL. Desarrollo continúa T22. |
| 2026-12-30 · MOT-02B | `fix/source-coverage` · `a946ee4` | [T22](qa/mot-02b-monitoreo.md). Pasan 250 controles .NET aislados y 15 del portal. | QA debe validar migración, caché y monitoreo. Sigue T23. |
| 2026-12-30 · MOT-02B | `fix/source-coverage` · `dc24801` | [T23](qa/mot-02b-piloto-calidad.md). 251 controles .NET aislados y 6 Python aprobados. 48 observaciones reproducibles. | FINRA devuelve un homónimo. Cumplimiento debe revisar el tratamiento por nombre. QA debe medir con proveedores. |
| 2026-12-31 · MOT-04 | `fix/source-coverage` · `0d6e23c` | [T24](qa/mot-04-identidad.md). 256 controles .NET aislados, 6 Python y 55 del portal aprobados. | Cumplimiento y QA deben validar identidad y monitoreo. Sigue T09 de bajas oficiales. |

En cada nueva fila incluir fecha, ID, rama, commit o PR, pruebas ejecutadas y resultado, bloqueo, responsable propuesto y siguiente paso. Para trasladar cambios al repositorio corporativo registrar el parche o commit equivalente y verificar la base de destino. La actualización de `main` puede iniciar QA.
