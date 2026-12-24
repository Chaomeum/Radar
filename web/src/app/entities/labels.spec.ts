import {
  EXECUTION_PROFILE,
  RISK_LEVEL,
  SCREENING_STATUS,
  SEARCH_STATUS,
  SOURCE_CATEGORY,
  SUBJECT_TYPE,
  evidenceFileName,
  isInProgress,
  label,
  tone,
} from './labels';
import {
  RISK_LEVELS,
  SCREENING_STATUSES,
  SEARCH_STATUSES,
  SOURCE_CATEGORIES,
  SUBJECT_TYPES,
} from './radar.models';

describe('labels', () => {
  it('todo valor de los enums del backend tiene etiqueta en español', () => {
    const check = (values: readonly string[], map: Record<string, unknown>) =>
      values.forEach((v) => expect(map[v], v).toBeDefined());
    check(SUBJECT_TYPES, SUBJECT_TYPE);
    check(SCREENING_STATUSES, SCREENING_STATUS);
    check(SEARCH_STATUSES, SEARCH_STATUS);
    check(RISK_LEVELS, RISK_LEVEL);
    check(SOURCE_CATEGORIES, SOURCE_CATEGORY);
    check(['Http', 'Browser', 'Python', 'Slow'], EXECUTION_PROFILE);
  });

  it('traduce estados y cae al valor original si no lo conoce', () => {
    expect(label(SEARCH_STATUS, 'Skipped')).toBe('Omitida');
    expect(label(SEARCH_STATUS, 'Otro')).toBe('Otro');
    expect(label(SEARCH_STATUS, null)).toBe('—');
    expect(tone(SEARCH_STATUS, 'Failed')).toBe('danger');
    expect(tone(SEARCH_STATUS, 'Otro')).toBe('neutral');
  });

  it('detecta búsquedas en curso', () => {
    expect(isInProgress('Pending')).toBe(true);
    expect(isInProgress('Running')).toBe(true);
    expect(isInProgress('Completed')).toBe(false);
    expect(isInProgress('CompletedWithErrors')).toBe(false);
  });

  it('arma el nombre de la evidencia según su tipo', () => {
    expect(evidenceFileName('Html', 'abc')).toBe('evidencia-abc.html');
    expect(evidenceFileName('PDF', 'abc')).toBe('evidencia-abc.pdf');
    expect(evidenceFileName('raro', 'abc')).toBe('evidencia-abc.bin');
  });
});
