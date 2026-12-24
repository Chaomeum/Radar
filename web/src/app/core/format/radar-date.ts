import { Pipe, PipeTransform } from '@angular/core';

/** Un único formato por tipo de fecha: así el portal no mezcla 12 h y 24 h ni día/mes con mes/día. */
export type DateKind = 'date' | 'datetime' | 'datetime-seconds' | 'time';

const LOCALE = 'es-PE';
const PLACEHOLDER = '—';

function parts(date: Date, timeZone?: string): Record<string, string> {
  const formatter = new Intl.DateTimeFormat(LOCALE, {
    year: 'numeric',
    month: '2-digit',
    day: '2-digit',
    hour: '2-digit',
    minute: '2-digit',
    second: '2-digit',
    hourCycle: 'h23',
    timeZone,
  });
  return Object.fromEntries(formatter.formatToParts(date).map((p) => [p.type, p.value]));
}

/** `dd/MM/yyyy`, `dd/MM/yyyy HH:mm`, `dd/MM/yyyy HH:mm:ss` o `HH:mm:ss` (24 h) en la zona horaria del navegador. */
export function formatDate(
  value: string | number | Date | null | undefined,
  kind: DateKind = 'datetime',
  timeZone?: string,
): string {
  if (value === null || value === undefined || value === '') {
    return PLACEHOLDER;
  }
  // Una fecha sin hora (`2024-05-01`) no es un instante: no debe moverse por la zona horaria.
  const dateOnly = typeof value === 'string' ? /^(\d{4})-(\d{2})-(\d{2})$/.exec(value) : null;
  if (dateOnly) {
    return `${dateOnly[3]}/${dateOnly[2]}/${dateOnly[1]}`;
  }
  const date = value instanceof Date ? value : new Date(value);
  if (Number.isNaN(date.getTime())) {
    return PLACEHOLDER;
  }
  const p = parts(date, timeZone);
  const day = `${p['day']}/${p['month']}/${p['year']}`;
  switch (kind) {
    case 'date':
      return day;
    case 'time':
      return `${p['hour']}:${p['minute']}:${p['second']}`;
    case 'datetime-seconds':
      return `${day} ${p['hour']}:${p['minute']}:${p['second']}`;
    default:
      return `${day} ${p['hour']}:${p['minute']}`;
  }
}

/** `{{ valor | fecha }}` o `{{ valor | fecha: 'date' }}`; un valor vacío o inválido se muestra como «—». */
@Pipe({ name: 'fecha' })
export class FechaPipe implements PipeTransform {
  transform(value: string | number | Date | null | undefined, kind: DateKind = 'datetime'): string {
    return formatDate(value, kind);
  }
}
