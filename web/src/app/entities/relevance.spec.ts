import { RELEVANCE_HINT, formatRelevance } from './relevance';

describe('formatRelevance', () => {
  it('muestra la relevancia de 0 a 1 como porcentaje entero', () => {
    expect(formatRelevance(0.87)).toBe('87 %');
    expect(formatRelevance(1)).toBe('100 %');
    expect(formatRelevance(0.6)).toBe('60 %');
    expect(formatRelevance(0.875)).toBe('88 %');
  });

  it('usa guion cuando no hay relevancia y acota valores fuera de rango', () => {
    expect(formatRelevance(null)).toBe('—');
    expect(formatRelevance(undefined)).toBe('—');
    expect(formatRelevance(1.4)).toBe('100 %');
  });

  it('explica qué significa la relevancia', () => {
    expect(RELEVANCE_HINT).toContain('realmente al tercero');
  });
});
