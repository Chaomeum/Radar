/** Intervalo base de consulta del detalle de una búsqueda en curso. */
export const POLL_INTERVAL_MS = 3000;
export const MAX_POLL_INTERVAL_MS = 60_000;

/** Espera antes del siguiente intento: el intervalo base, duplicado por cada fallo seguido, con tope. */
export function nextPollDelay(failures: number): number {
  return Math.min(POLL_INTERVAL_MS * 2 ** Math.max(0, failures), MAX_POLL_INTERVAL_MS);
}
