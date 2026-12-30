# T12 y T14 · Rol del tercero y rectificaciones

Cambio `c91bd91` sobre `9387d74`. El control se aplica a Medios Adversos (AM) cuando la clasificación procede de la taxonomía, incluido el modo de respaldo. No se invocó un modelo externo.

## Resultado en los casos sintéticos

| Texto relativo al tercero | Decisión observada |
| --- | --- |
| Denuncia o denunció narcotráfico | Conservar la noticia como posible denunciante y pedir revisión |
| Fue denunciada por narcotráfico | Conservar la acusación y el riesgo de la categoría |
| Es víctima | Conservar la clasificación de víctima, sin hallazgo |
| Es investigada, acusada o condenada | Mantener el rol y la severidad de la categoría de prueba |
| Fue absuelta o el tribunal la absolvió nombrándola | Mostrar la absolución para revisión, sin otro hallazgo |
| Solo se menciona o hay negación o contradicción reconocida | Solicitar revisión sin atribuir la conducta |
| Condena del tercero y absolución de otra empresa en el mismo titular | Mantener la condena del tercero en el ejemplo probado |

La condena y la absolución posterior en publicaciones distintas conservan ambas referencias y un único hallazgo. El motor no declara el cierre del caso. Se necesita comprobar identidad, expediente, fecha y firmeza antes de cambiar la situación histórica.

## Evidencia y validación

- El detalle por artículo guarda `contextReviewReason` y un resumen explicativo en la evidencia HTML. Se usa el rol compatible `Mentioned` para los casos en revisión. Un vínculo gubernamental independiente puede seguir generando un hallazgo.
- El resultado AM lleva `requiresContextReview`. El código `VerifyNewsContext` activa un aviso en el portal y el PDF. Una respuesta parcial o limitada conserva prioridad en el aviso de fuente.
- La huella de caché pasa a versión 3. No se reutiliza como clasificación original una decisión ajustada por contexto. Desplegar API y worker coordinadamente y actualizar el portal.
- Pasaron 206 pruebas .NET aisladas, incluidas las de taxonomía, el conector, monitoreo y generación de PDF. La dependencia privada impide verificar aquí la API completa y SQL.
- Pasaron las 34 pruebas del detalle de búsqueda y el control de convenciones del portal. En la suite completa pasaron 347 de 351. Los cuatro fallos de accesibilidad del botón de notificaciones (`label-content-name-mismatch`) también se reprodujeron en `9387d74` con las mismas dependencias.

## Límites y siguiente validación

Las reglas de rol buscan expresiones en español próximas al nombre normalizado dentro del titular y los fragmentos. Pueden fallar con alias, pronombres, sintaxis distinta o varios hechos. La regla de mera mención se aplica cuando la taxonomía devuelve `Mentioned` y una conducta adversa. El clasificador general y las respuestas directas de Foundry siguen sin cambios.

En QA ejecutar los casos de la tabla con la configuración real y comparar JSON, HTML, portal y PDF. Medir falsos positivos, omisiones y volumen de revisión con una muestra etiquetada antes de ampliar las reglas. Para evaluar un LLM, comparar los mismos ejemplos de múltiples actores, negaciones y referencias entre publicaciones una vez autorizada la evaluación.
