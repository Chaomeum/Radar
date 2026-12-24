import type { RadarNotification } from './radar.models';

/** Type of the notification raised when a monitoring run finishes. */
export const RUN_COMPLETED = 'monitoring.run.completed';

export const plural = (value: number, one: string, many: string): string =>
  `${value} ${value === 1 ? one : many}`;

/** Numeric field of the notification payload; missing values count as zero. */
export const dataCount = (n: RadarNotification, key: string): number => Number(n.data[key] ?? 0);

/** One-line headline shared by the Notificaciones page and the sidebar popover. */
export function notificationTitle(n: RadarNotification): string {
  if (n.type !== RUN_COMPLETED) {
    return 'Novedad en tu monitoreo';
  }
  const changed = dataCount(n, 'suppliersNewFindings') + dataCount(n, 'suppliersChanged');
  return changed > 0
    ? plural(changed, 'tercero con novedades', 'terceros con novedades')
    : 'Revisión terminada sin novedades';
}

/** A monitoring-run notification opens its changes in Monitoreo (`/monitoreo?corrida=`). */
export function notificationRunQuery(n: RadarNotification): { corrida: string } | null {
  const runId = n.data['runId'];
  return typeof runId === 'string' ? { corrida: runId } : null;
}

/** Whether the monitoring run behind the notification found suppliers with changes. */
export const notificationHasNews = (n: RadarNotification): boolean =>
  n.type === RUN_COMPLETED &&
  dataCount(n, 'suppliersNewFindings') + dataCount(n, 'suppliersChanged') > 0;

/** What started the monitoring run (manual or which schedule); `null` for other notification types. */
export function notificationOrigin(n: RadarNotification): string | null {
  if (n.type !== RUN_COMPLETED) {
    return null;
  }
  const schedule = n.data['scheduleName'];
  return n.data['trigger'] === 'Manual'
    ? 'Revisión manual'
    : typeof schedule === 'string' && schedule
      ? `Revisión programada «${schedule}»`
      : 'Revisión programada';
}
