# MOT-02B · T21 · Cobertura de la búsqueda

Rama `fix/source-coverage`, cambio `3b1e791`. Requiere [T18–T20](mot-02b-piloto.md) y su migración. T21 no agrega otra migración.

## Qué debe cuadrar

El detalle y los resultados de la API exponen `coverage`. Para una búsqueda individual se espera el mismo desglose en el portal y en el PDF una vez finalizada la ejecución.

- Elegidas = excluidas antes de planificar + planificadas.
- Planificadas = completadas sin caché + completadas desde caché + omitidas + fallidas + expiradas + canceladas + en curso.
- La cancelación se cuenta una sola vez aunque se almacene como fallo. En curso incluye pendientes y en ejecución.
- `reconciled` compara cantidades. Si falta el registro histórico de selección o exclusión, queda indeterminado. Una igualdad de totales por sí sola no garantiza que cada fuente respondió de forma completa.
- Una discrepancia exige revisión e impide una comparación automática en el PDF. Se conserva el riesgo de los hallazgos disponibles. Sin riesgo identificado y con revisión pendiente, la conclusión es «No concluyente».

## Verificación corporativa

1. Ejecutar `ScreeningNotApplicableTests` en el entorno con Chassis y SQL. Para una persona con dos fuentes elegidas y SUNAT excluida por tipo, comprobar una planificada, una excluida y conciliación positiva tanto en el detalle como en `/results`.
2. Probar los tres alcances del piloto. Comparar códigos y motivos de exclusión con la previsualización y contrastar los totales en API, portal y PDF. Hacer la comparación con la búsqueda finalizada para evitar cambios de estado entre lecturas.
3. Repetir una búsqueda dentro de la vigencia de caché. Verificar la fecha original de obtención, en hora local del portal y UTC del PDF. Una respuesta reutilizada no suma otra consulta sin caché.
4. Simular una omisión y un fallo. En el ejemplo sintético se eligen seis fuentes, se excluyen dos y se planifican cuatro. FINRA completa, OFAC reutiliza caché, SUNAT se omite e INDECOPI falla. El PDF muestra un guion en coincidencias para las dos últimas y el motivo en el detalle. Este ejemplo no acredita disponibilidad real.
5. Probar una respuesta parcial, una cancelación y un registro histórico sin selección. En una prueba controlada, simular una fuente faltante y comprobar la advertencia de discrepancia.

## Evidencia local

- Pasaron 242 controles .NET en un proyecto aislado con sustitutos de excepciones privadas, incluidos controles auxiliares y generación del PDF sintético. Falta ejecutar la API completa, la integración SQL y QA.
- Pasaron 36 pruebas del detalle y las convenciones de interfaz. En la suite completa pasaron 353 de 357. Persisten cuatro fallos de accesibilidad de NotificationBell por discrepancias entre el texto visible y el nombre accesible.
- Compilación de producción correcta con advertencia de tamaño inicial de 699,18 kB frente a 650 kB.

T22 queda pendiente para controlar cambios de alcance y compatibilidad de caché en monitoreo.
