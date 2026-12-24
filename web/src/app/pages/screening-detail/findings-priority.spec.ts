import { describe, expect, it } from 'vitest';
import type { Finding } from '../../entities/radar.models';
import { countBySeverity, mergeByNote, sortBySeverity, topSeverity } from './findings-priority';

const finding = (id: string, severity: string | null): Finding =>
  ({ id, severity }) as unknown as Finding;

describe('mergeByNote', () => {
  const note = (id: string, riskCategory: string, severity: string): Finding =>
    ({ id, riskCategory, severity, url: 'https://x/n1', description: 'Nota' }) as Finding;

  it('une la misma nota emitida por varias categorías con la severidad más alta', () => {
    const merged = mergeByNote([note('1', 'A', 'Medium'), note('2', 'B', 'High')]);
    expect(merged.length).toBe(1);
    expect(merged[0].categories).toEqual(['A', 'B']);
    expect(merged[0].severity).toBe('High');
  });

  it('no une hallazgos sin enlace ni notas distintas', () => {
    expect(mergeByNote([finding('a', 'Low'), finding('b', 'Low')]).length).toBe(2);
    const other = { ...note('3', 'A', 'Low'), url: 'https://x/n2' };
    expect(mergeByNote([note('1', 'A', 'Low'), other]).length).toBe(2);
  });
});

describe('findings-priority', () => {
  const list = [
    finding('a', 'Low'),
    finding('b', null),
    finding('c', 'High'),
    finding('d', 'Medium'),
  ];

  it('ordena de más a menos grave sin mutar la entrada', () => {
    expect(sortBySeverity(list).map((f) => f.id)).toEqual(['c', 'd', 'a', 'b']);
    expect(list[0].id).toBe('a');
  });

  it('toma la severidad más alta y cero sin hallazgos', () => {
    expect(topSeverity(list)).toBeGreaterThan(topSeverity([finding('x', 'Medium')]));
    expect(topSeverity([])).toBe(0);
  });

  it('cuenta por severidad de la más grave a la menos grave', () => {
    expect(countBySeverity([...list, finding('e', 'High')])).toEqual([
      { severity: 'High', count: 2 },
      { severity: 'Medium', count: 1 },
      { severity: 'Low', count: 1 },
    ]);
  });
});
