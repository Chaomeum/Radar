# MOT-02B · T22 · Monitoreo y caché

Cambio `a946ee4` sobre `43da21f`. Antes de iniciar la API, aplicar en orden las migraciones del proyecto hasta [V20270104100000](../../src/Radar.Api/Resources/Db/Migration/V20270104100000__screening_policy_key.sql). La columna nullable `radar.screening_requests.policy_key` queda vacía para el histórico. No reconstruirla con el catálogo actual.

## Decisiones

- Cada ejecución guarda una huella de la aplicación, el sujeto, el nombre, el tipo de documento, el modo, la lista de fuentes candidatas ordenada por código, su configuración de búsqueda y la taxonomía cuando corresponde. La huella se usa internamente. La modalidad y las exclusiones se conservan como en T18. Si cambia la lógica de elegibilidad o cotejo fuera del catálogo, incrementar la versión de ScreeningPolicy.
- Se compara la selección completa. Un cambio incluso en una sola fuente puede provocar nuevas consultas para todas. Es una decisión conservadora cuyo impacto en latencia y costo debe medirse en T23.
- El monitoreo programado mantiene la modalidad recomendada y fuerza una consulta nueva. El resultado anterior que puede recibir el conector y la caché directa requieren la misma política de origen. Se mantienen los controles de vigencia, esquema y cobertura de noticias. La actualización manual sigue sin adjuntar resultados previos.
- Para inferir cierres en monitoreo se exigen políticas verificables e iguales, selección conciliada, las mismas fuentes con respuesta y ejecuciones completas sin caché ni respuestas parciales. Se conserva la regla que impide inferir cierres por desaparición de noticias.
- Si no hay comparación válida, los hallazgos nuevos o agravados siguen en el detalle. En ausencia de esas señales se inicia una nueva referencia (`Baseline`). El detalle indica `COVERAGE_NOT_COMPARABLE` en ambos casos. Sin fuente que responda se mantiene el estado fallido. El PDF omite comparaciones incompatibles. No se modifica el cálculo de severidad.
- La comparación usa la búsqueda anterior. Una nueva referencia no equivale a conservar una lista acumulada de alertas abiertas. Las notificaciones configuradas solo para cambios mantienen el tratamiento habitual de las líneas de base.

## Prueba corporativa

Ejecutar en una base de prueba con las dependencias privadas disponibles.

```sh
dotnet test tests/Radar.IntegrationTests --filter 'FullyQualifiedName~PreviousResultAttachmentTests|FullyQualifiedName~MonitoringTests'
```

1. Con OFAC y AM habilitadas, repetir una exhaustiva con caché vigente. Cambiar a recomendada manteniendo al mismo tercero. Verificar que no se reutiliza el resultado ni se adjunta al mensaje. Repetir con actualización automática.
2. Ejecutar dos rondas con una coincidencia solo en la primera y política histórica desconocida. Esperar cero cierres en SQL, aviso en el portal y ausencia de comparativa en PDF.
3. Retirar una fuente o cambiar la configuración de otra entre rondas. Incluir una coincidencia nueva y una agravada. Verificar que se muestran ambas y que no se declara resuelta la anterior.
4. Repetir sin cambios con ambas respuestas completas y frescas como control positivo. Comprobar que la comparación vuelve a funcionar. Contrastar también la identidad del screening anterior en reporte y monitoreo.

## Evidencia local

Pasaron 250 controles .NET aislados con sustitutos de excepciones de Chassis, incluidas pruebas auxiliares. Pasaron las 15 pruebas del portal de monitoreo y las convenciones de interfaz. La suite completa del portal registró 353 aprobadas de 357 y cuatro fallos previos de accesibilidad en NotificationBell. La compilación de producción advierte que el paquete inicial supera el presupuesto de 650 kB. Quedan pendientes la API corporativa, la migración, las pruebas SQL y QA.
