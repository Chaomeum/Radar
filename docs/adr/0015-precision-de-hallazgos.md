# ADR 0015: precisión de los hallazgos adversos

- **Estado:** Aceptada.
- **Fecha:** 2026-12-14

## Contexto

Comparamos en QA tres búsquedas de la misma persona en Perú: dos de iHub AI (2026-12-14) y una del 2026-12-07. El
resultado mostró tres problemas de precisión que no dependen de que las fuentes funcionen:

1. **Falso positivo por mención.** El clasificador `taxonomy-v1` (`TaxonomyRiskClassifier`) marcó como
   «Terrorismo y crimen organizado» un titular en el que la persona solo declaraba «cero tolerancia con quienes
   delinquen». Detectó que la persona solo estaba mencionada (`Mentioned`), pero eso baja la severidad solo un nivel:
   de alta a media. La búsqueda terminó en riesgo medio.
2. **Conteos inflados.**
   - En GOBPE, el mismo comunicado publicado por varias entidades cuenta varias veces.
   - En medios adversos, un artículo produce un hallazgo por cada categoría.
   - Los artículos casi idénticos de medios que se replican entre sí cuentan por separado.
3. **Vínculos tratados como conducta.** Los vínculos con el gobierno o de PEP (`GovernmentPepLinks`) cuentan como
   «adversos», aunque no describen una conducta.

Un analista lee el conteo y el nivel de riesgo antes que el detalle. Si los dos están inflados, revisa de más y deja de
confiar en la herramienta.

## Decisión

### Identidad de un hecho

Un hallazgo representa un **hecho**, no una publicación.

- **GOBPE:** dos publicaciones son el mismo hecho si tienen el mismo título normalizado (sin mayúsculas, tildes,
  espacios ni signos de puntuación sobrantes) y la misma fecha. Se fusionan en un solo hallazgo que conserva todas las
  entidades y todas las URL como evidencia.
- **Medios adversos:** dos artículos son el mismo hecho si tienen la misma URL canónica, o el mismo título normalizado
  con fechas a no más de 2 días. El hallazgo fusionado conserva todas las URL.
- **Categorías:** un hecho con varias categorías las conserva todas, pero cuenta una sola vez.
- **Conteo:** `MatchCount` cuenta hechos distintos.
- **Orden:** el resultado sale en un orden determinista.

### Conducta y vínculos

El resumen informa por separado los hallazgos de **conducta** y los **vínculos** de PEP o de gobierno. Los campos que
ya existen conservan su significado; los nuevos se agregan, sin romper el contrato. El nivel de riesgo sigue siendo la
severidad más alta entre los hallazgos (`RiskLevels`).

### Clasificador `taxonomy-v2`

- **Tope por mención.** En las categorías de conducta, si la persona solo está mencionada, la severidad queda como
  máximo en baja. Las acusaciones, investigaciones y condenas mantienen la regla actual.
- **Declaraciones.** Las frases en las que la persona habla del delito en general («cero tolerancia», «lucha contra»,
  «combatir») sin ser quien lo comete se clasifican como mención.
- **Qué es adverso.** Solo son adversas las categorías de conducta. Los vínculos de PEP o de gobierno siguen como
  hallazgos, pero no adversos.
- **Versiones.** Es una versión nueva: `taxonomy-v1` no se edita. Las clasificaciones guardadas
  (`ReusingRiskClassifier`, [ADR 0012](0012-reutilizacion-de-resultados.md)) se reutilizan solo si son de la misma
  versión.
- **Conjunto de referencia.** Un conjunto de titulares etiquetados en español y en inglés (*golden set*) se versiona
  con las pruebas. Una regla nueva entra solo si no empeora ese conjunto.

## Fundamento

- **La identidad decide el conteo.** Agrupar por una clave de identidad estable y conservar las variantes como
  evidencia es lo mismo que hace un consumidor idempotente con mensajes repetidos
  ([*Idempotent Receiver*](https://www.enterpriseintegrationpatterns.com/patterns/messaging/IdempotentReceiver.html)):
  el mismo hecho llega varias veces y se procesa una vez. Ninguna evidencia se pierde, porque se fusionan las URL.
- **Precisión antes que exhaustividad en el resumen, exhaustividad en el detalle.** El tope por mención no oculta el
  artículo: lo deja como hallazgo de severidad baja, y el analista lo sigue viendo. Solo deja de subir el nivel de
  riesgo de la búsqueda.
- **Versionar el modelo de decisión.** Cambiar las reglas en la misma versión mezclaría, en la reutilización y en los
  tableros, resultados que se calcularon con reglas distintas. Con una versión nueva se pueden comparar y revertir
  (Well-Architected, [OE:11 *Safe deployment practices*](https://learn.microsoft.com/en-us/azure/well-architected/operational-excellence/safe-deployments)).
- **Medir antes de cambiar.** El conjunto de referencia hace que cada mejora del clasificador sea comprobable y evita
  arreglar un caso rompiendo otro.

## Alternativas descartadas

- **Pasar al clasificador de Foundry (`foundry-v1`).** Puede dar más precisión, pero cuesta dinero por búsqueda y envía
  los titulares a un modelo externo. Es una decisión de operación y de datos aparte. Este ADR mejora el clasificador
  determinista, que se queda como respaldo.
- **Quitar los hallazgos de simple mención.** Se perdería contexto que el analista sí necesita, por ejemplo para saber
  si la persona se pronunció sobre un caso.
- **Deduplicar en el portal.** Los conteos también llegan por API y por webhook a iHub AI. Hay que corregirlos en el
  origen.

## Consecuencias

- Dos PR independientes: uno para la deduplicación y los conteos, y otro para `taxonomy-v2`.
- Las búsquedas antiguas conservan sus conteos y su versión del clasificador. Los tableros comparan por versión.
- El PR #137 también cambia `AdverseMediaScraper`. La deduplicación va en un tipo propio para que el choque entre los
  dos PR sea mínimo.
