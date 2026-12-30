# MOT-02B · Piloto de alcance configurable

[Backlog](../backlog-motor.md) · [Auditoría de T17](mot-02b-alcance.md) · Base `91eb009` · API `4b9ba1e` · Portal `2766ae4`

## Demostración en Nueva búsqueda

Elegir un cliente de prueba con OFAC, FINRA y SECOP activas y seleccionadas. Ingresar una empresa de Perú con RUC de prueba válido. Observar la lista de fuentes incluidas y las exclusiones antes de enviar.

| Modalidad | Selección | Resultado esperado con esas tres fuentes |
|---|---|---|
| Recomendada | Predeterminada | OFAC. FINRA y SECOP quedan fuera por país. |
| Exhaustiva | Todas las habilitadas | OFAC y FINRA. SECOP mantiene la restricción territorial. |
| Personalizada | FINRA y SECOP | Solo FINRA. Debe explicarse la exclusión de SECOP. |

Mantener PE en las tres pruebas. Abrir la última y pulsar «Volver a consultar». Debe conservar la selección personalizada, incluida SECOP, y solicitar actualización en vivo. Probar también una selección sin fuentes aplicables y un RUC con dígito de control incorrecto para SUNAT. El portal deshabilita Buscar si no queda ninguna fuente consultable.

## Contrato y límites

- `POST /api/v1/screenings` admite `scope`. Omitirlo equivale a `Recommended` y conserva la compatibilidad de solicitudes anteriores, incluido el filtro opcional `sources`. `Exhaustive` usa todas las fuentes habilitadas y rechaza una lista no vacía. `Custom` exige una lista explícita no vacía. La modalidad cambia la huella de idempotencia, conservando la identidad del tercero.
- `GET /api/v1/sources` devuelve `allowsForeignName` y la regla de validación `taxIdChecksum`. El portal calcula la vista previa localmente con estos datos. La API valida de nuevo al crear la búsqueda. Una edición del catálogo durante el llenado del formulario puede cambiar el resultado. Recargar para obtener la selección actual.
- Solo se amplía el país para los 19 pares de código y jurisdicción auditados en [SearchScope](../../src/Radar.Api/Screening/SearchScope.cs) si siguen buscando por nombre. El tipo de persona sigue siendo obligatorio. El mensaje de una consulta extranjera ampliada conserva el país real y omite el documento y el resultado anterior. La actualización en vivo sigue siendo independiente del alcance.
- El detalle registra la modalidad. Personalizada reconstruye la lista de búsquedas y exclusiones al repetir. Exhaustiva vuelve a evaluar la selección vigente del cliente. Casos históricos sin modalidad conservan la repetición anterior. Siguen pendientes conciliación de reportes (T21), monitoreo programado y cambios de política de caché (T22), rendimiento y homónimos con proveedores (T23). La restricción de FTODELIST sigue pendiente de T09.

## Verificación local

Los controles del planificador y de la vista previa para los 64 códigos activos de T17, sin caché y con documento compatible, dieron 27 y 40 fuentes para empresa PE y 22 y 36 para persona natural PE en recomendada y exhaustiva, respectivamente. Se comprobó la planificación sin consultas a proveedores. Los números efectivos dependen del cliente.

- 239 pruebas .NET aisladas aprobadas. Se enlazaron los archivos de entrada, reglas, planificación y pruebas a un proyecto temporal, con sustitutos de excepciones de Chassis y una comprobación del catálogo. No se compiló la API completa.
- 52 pruebas web de selección, creación y detalle aprobadas. Suite completa con 352 de 356 aprobadas. Persisten los [cuatro fallos previos de accesibilidad](mot-04-contexto.md) en notificaciones. Convenciones del portal aprobadas.
- Compilación Angular de producción correcta con advertencia de tamaño inicial de 699,13 kB frente a 650 kB.

## Validación corporativa pendiente

1. Integrar en orden los commits indicados o aplicar el parche sobre la base indicada. Verificar primero la compatibilidad con los cambios corporativos posteriores a la base.
2. Con el paquete privado y SQL Server de pruebas disponibles, ejecutar desde la raíz

```sh
dotnet test tests/Radar.UnitTests/Radar.UnitTests.csproj --filter "FullyQualifiedName~SearchPlannerTests|FullyQualifiedName~ScreeningInputTests"
dotnet test tests/Radar.IntegrationTests/Radar.IntegrationTests.csproj --filter "FullyQualifiedName~ScreeningNotApplicableTests|FullyQualifiedName~MigrationSmokeTests"
```

3. Verificar que la migración `V20270103100000__screening_search_scope.sql` se aplica antes de servir solicitudes con la nueva API. Agrega la columna nullable `radar.screening_requests.search_scope`. Confirmar que las filas anteriores permanecen con valor nulo. Actualizar el portal después de la API.
4. Revisar la bandeja de salida con datos sintéticos. El mensaje de FINRA para PE debe conservar PE y carecer de documento. Comprobar el rechazo de códigos ajenos al cliente y la repetición con la misma clave de idempotencia cambiando modalidad. Validar cada caso en el detalle antes de habilitar el piloto.
