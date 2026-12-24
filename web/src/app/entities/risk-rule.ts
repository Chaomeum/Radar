/**
 * Regla que determina el nivel de riesgo de toda la búsqueda. Refleja `RiskLevels.From` (máxima severidad de los
 * hallazgos) y los umbrales de cada fuente. El PDF usa el mismo texto en `ReportLabels.RiskRule`; una prueba
 * (`RiskRuleTextTests`) falla si los dos se separan.
 */
export const RISK_RULE_TITLE = '¿Cómo se calcula el nivel de riesgo?';

export interface RiskRuleSection {
  heading: string;
  items: readonly string[];
}

export const RISK_RULE: readonly RiskRuleSection[] = [
  {
    heading: 'Regla general',
    items: [
      'El nivel de riesgo de la búsqueda es el de su hallazgo más grave entre todas las fuentes consultadas.',
      'Los hallazgos no se suman ni se promedian.',
    ],
  },
  {
    heading: 'Niveles de riesgo',
    items: [
      'Alto: hay al menos un hallazgo de severidad alta.',
      'Medio: no hay hallazgos altos, pero sí al menos uno de severidad media.',
      'Bajo: solo hay hallazgos de severidad baja.',
      'Sin riesgo: no se encontraron hallazgos.',
    ],
  },
  {
    heading: 'Cómo se define la severidad de cada hallazgo',
    items: [
      'Listas y registros internacionales: cada coincidencia de nombre o documento es un hallazgo. Si coincide el documento o el nombre es prácticamente idéntico, la severidad es alta; si la coincidencia es parcial, se considera un posible homónimo y la severidad es baja.',
      'Registros de Perú (SUNAT, OSCE, SEACE, INDECOPI): la severidad depende de la condición del registro; por ejemplo, un RUC «no habido» o dado de baja es de severidad alta.',
      'Medios adversos: solo se consideran las noticias que se refieren al tercero y le atribuyen hechos adversos. La severidad es la de la categoría de riesgo más alta de la nota. Si el tercero es víctima o solo se le menciona, no se genera hallazgo.',
    ],
  },
  {
    heading: 'Aspectos a considerar',
    items: [
      'Las fuentes sin resultado (con error, expiradas, canceladas o que no aplican al tercero) no aportan hallazgos y no modifican el nivel.',
      'Si alguna fuente no respondió, el resultado es parcial: el nivel podría estar subestimado, y “Sin riesgo” solo significa que no se encontró resultado en las fuentes disponibles.',
    ],
  },
];
