import { formatDate } from './radar-date';

describe('formatDate', () => {
  const instant = '2026-03-07T15:04:09Z';

  it('usa un solo formato de 24 h por tipo de fecha', () => {
    expect(formatDate(instant, 'date', 'UTC')).toBe('07/03/2026');
    expect(formatDate(instant, 'datetime', 'UTC')).toBe('07/03/2026 15:04');
    expect(formatDate(instant, 'datetime-seconds', 'UTC')).toBe('07/03/2026 15:04:09');
    expect(formatDate(instant, 'time', 'UTC')).toBe('15:04:09');
  });

  it('respeta la zona horaria pedida y no usa AM/PM', () => {
    expect(formatDate(instant, 'datetime', 'America/Lima')).toBe('07/03/2026 10:04');
    expect(formatDate('2026-03-07T23:30:00Z', 'datetime', 'America/Lima')).toBe('07/03/2026 18:30');
  });

  it('no mueve una fecha sin hora por la zona horaria', () => {
    expect(formatDate('2024-05-01', 'date', 'America/Lima')).toBe('01/05/2024');
  });

  it('muestra un guion cuando no hay fecha o no es válida', () => {
    expect(formatDate(null)).toBe('—');
    expect(formatDate(undefined)).toBe('—');
    expect(formatDate('no es fecha')).toBe('—');
  });
});
