# Verificación de resultados de Radar

[Ejemplo de informe con datos ficticios](ejemplo-no-concluyente.pdf). Se generó con el renderizador real y tres estados simulados. Sirve para revisar mensajes y presentación. No acredita el estado de las fuentes externas.

## Qué cambia

El nivel sigue siendo la mayor severidad observada. En el detalle de una búsqueda y en el PDF, un nivel `None` se presenta como «No concluyente» cuando falta cobertura o hace falta revisar algún dato. Un nivel alto, medio o bajo permanece visible junto al aviso. Se consideran las búsquedas planificadas. Una fuente excluida de antemano por país o tipo no cuenta como fallo. Una búsqueda planificada que queda omitida sí requiere revisión.

En `GET /api/v1/screenings/{id}/results`, leer `subjects[].sources[].reviewCode` además de `status`, `result.isPartial` y `riskLevel`. Un valor nulo u omitido indica que no se comunicó un motivo. Los resultados históricos sin las nuevas señales necesitan una consulta nueva. Ante un código desconocido, pedir revisión.

| Caso | Señal esperada | Qué comprobar |
|---|---|---|
| OFAC sin coincidencia del tipo solicitado y nombre idéntico en el otro tipo | `VerifySubjectType` | Dos o más palabras clave, incluidas variantes de alias, con el mismo nombre normalizado y sin importar el orden. La advertencia no suma coincidencias ni cambia el riesgo. |
| Consulta fallida, expirada, omitida, cancelada o sin resultado | `MissingResult` | Revisar el estado y el error. No interpretar cero como descarte. |
| Respuesta parcial de un proveedor | `PartialResult` | Conservar hallazgos disponibles. En monitoreo, una respuesta marcada parcial no resuelve los hallazgos ausentes de esa fuente. |
| Medios adversos con recorte | `ProcessingLimit` | Consultar en el payload los contadores de artículos, clasificaciones y hechos omitidos. |
| Coincidencia sin severidad válida | `MissingSeverity` | Revisar la clasificación antes de concluir. |
| Todas las consultas completas, sin coincidencias | Sin aviso | El detalle y el PDF indican «Sin hallazgos». |

## Validación corporativa

Desde la raíz del repositorio con el acceso corporativo a NuGet y Docker disponibles, ejecutar en PowerShell

```powershell
dotnet test tests/Radar.UnitTests --filter "FullyQualifiedName~OfacScreeningTests|FullyQualifiedName~IndecopiTests|FullyQualifiedName~AdverseMedia|FullyQualifiedName~ScreeningReportBuilderTests|FullyQualifiedName~RiskRuleTextTests|FullyQualifiedName~FindingsDiffTests"
dotnet test tests/Radar.IntegrationTests --filter "FullyQualifiedName~OpenApiContractTests|FullyQualifiedName~Monitoring"
.\scripts\radar.ps1 -NoPython
```

1. Usar «Volver a consultar» para evitar resultados almacenados de una versión anterior. La lista SDN tiene su propia caché en el worker. Comprobar fecha y versión de la lista.
2. Para OFAC, elegir una ficha pública vigente **de SDN** y probar el nombre completo primero con el tipo correcto y luego con el contrario. La comparación complementaria es exacta tras normalizar. No se espera advertencia por una grafía diferente o por registros exclusivos de otra lista.
3. Para AM, comparar proveedor, edición, fecha, enlaces, errores y los campos `beyondArticleLimit`, `beyondClassificationLimit` y `beyondFindingLimit`. Pueden coexistir recorte y error parcial. El error tiene prioridad en el aviso. Los límites configurados conservan la política de caché. El monitoreo automático distingue las respuestas parciales mediante `isPartial`, no los recortes por configuración.
4. Para INDECOPI, contrastar la misma consulta con el portal oficial. Registrar estado y código de error sin conservar credenciales ni documentos. Confirmar con una muestra autorizada que la cabecera incluye los totales requeridos y que los valores de UIT usan punto decimal.
5. Comparar el detalle, la respuesta de la API y el PDF. En revisión automática, comprobar que el PDF omite la comparación si cambia el conjunto de fuentes o alguna búsqueda requiere revisión.

El despliegue requiere actualizar worker, API y portal. No hay cambios de base de datos. Los webhooks existentes siguen comunicando el resumen. Para revisar el motivo de cada fuente hay que consultar los resultados.
