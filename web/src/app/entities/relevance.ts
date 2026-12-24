/** Relevancia de un hallazgo (0 a 1) como porcentaje entero, por ejemplo 0.87 → «87 %». */
export function formatRelevance(value: number | null | undefined): string {
  return value === null || value === undefined || Number.isNaN(value)
    ? '—'
    : `${Math.round(Math.min(Math.max(value, 0), 1) * 100)} %`;
}

/** Texto corto (tooltip) del encabezado de la columna «Relevancia». */
export const RELEVANCE_HINT =
  'Probabilidad de que el hallazgo se refiera realmente al tercero buscado (0 a 100 %).';

/** Explicación completa de la relevancia para la leyenda. */
export const RELEVANCE_EXPLANATION =
  'Relevancia: qué tan seguro es que la nota o el registro trata realmente del tercero buscado, de 0 a 100 %. En medios adversos la estima el clasificador al comparar nombre, país, documento y contexto: 90 % o más es el nombre completo más un dato que coincide (por ejemplo el RUC); de 70 a 89 %, nombre completo con contexto coherente; menos de 40 %, probablemente otra persona o empresa. En listas de sanciones y registros equivale a la similitud del nombre (0 a 100); los registros de Perú consultados por documento muestran 100 %.';
