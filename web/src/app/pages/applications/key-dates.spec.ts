import { relativeTime } from './key-dates';

describe('relativeTime', () => {
  const now = new Date('2026-12-15T12:00:00Z');
  const at = (ms: number) => new Date(now.getTime() + ms).toISOString();
  const hour = 3_600_000;
  const day = 24 * hour;

  it('describe un vencimiento futuro', () => {
    expect(relativeTime(at(12 * day + hour), now)).toBe('en 12 días');
    expect(relativeTime(at(day + hour), now)).toBe('mañana');
    expect(relativeTime(at(5 * hour), now)).toBe('en 5 h');
    expect(relativeTime(at(10 * 60_000), now)).toBe('en menos de 1 h');
  });

  it('describe un último uso pasado', () => {
    expect(relativeTime(at(-30_000), now)).toBe('ahora');
    expect(relativeTime(at(-5 * 60_000), now)).toBe('hace 5 min');
    expect(relativeTime(at(-3 * hour), now)).toBe('hace 3 h');
    expect(relativeTime(at(-day - hour), now)).toBe('ayer');
    expect(relativeTime(at(-4 * day), now)).toBe('hace 4 días');
  });
});
