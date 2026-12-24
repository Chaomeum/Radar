const MINUTE = 60_000;
const HOUR = 60 * MINUTE;
const DAY = 24 * HOUR;

/** Distancia corta a una fecha, en español: «en 12 días», «hace 3 h», «ayer». */
export function relativeTime(value: string, now: Date): string {
  const diff = new Date(value).getTime() - now.getTime();
  const abs = Math.abs(diff);
  const days = Math.floor(abs / DAY);
  const hours = Math.floor(abs / HOUR);
  const minutes = Math.floor(abs / MINUTE);
  if (diff > 0) {
    if (days >= 2) {
      return `en ${days} días`;
    }
    if (days === 1) {
      return 'mañana';
    }
    return hours >= 1 ? `en ${hours} h` : 'en menos de 1 h';
  }
  if (minutes < 1) {
    return 'ahora';
  }
  if (hours < 1) {
    return `hace ${minutes} min`;
  }
  if (days < 1) {
    return `hace ${hours} h`;
  }
  return days === 1 ? 'ayer' : `hace ${days} días`;
}
