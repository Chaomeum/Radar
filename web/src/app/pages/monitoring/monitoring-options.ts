import type { Tone } from '../../entities/labels';
import type { MonitoringFrequency, MonitoringRunStatus } from '../../entities/radar.models';

export const FREQUENCIES: Record<MonitoringFrequency, string> = {
  Daily: 'Todos los días',
  Weekly: 'Cada semana',
  Biweekly: 'Cada dos semanas',
  Monthly: 'Cada mes',
};
export const WEEKDAYS = ['Domingo', 'Lunes', 'Martes', 'Miércoles', 'Jueves', 'Viernes', 'Sábado'];
export const TIME_ZONES = [
  'UTC',
  'America/Lima',
  'America/Bogota',
  'America/Mexico_City',
  'America/Santiago',
  'America/Argentina/Buenos_Aires',
  'Europe/Madrid',
];
export const RUN_STATUS: Record<MonitoringRunStatus, { label: string; tone: Tone }> = {
  Starting: { label: 'Iniciando', tone: 'info' },
  Running: { label: 'En curso', tone: 'info' },
  Completed: { label: 'Completada', tone: 'success' },
  Failed: { label: 'Fallida', tone: 'danger' },
};

/** Texto de la programación guardada, p. ej. «Cada semana, el domingo a las 09:53 (UTC)». */
export function scheduleText(s: {
  frequency: MonitoringFrequency;
  dayOfWeek: number;
  dayOfMonth: number;
  timeOfDay: string;
  timeZone: string;
}): string {
  const at = `a las ${s.timeOfDay} (${s.timeZone})`;
  switch (s.frequency) {
    case 'Daily':
      return `Todos los días ${at}`;
    case 'Monthly':
      return `Cada mes, el día ${s.dayOfMonth} ${at}`;
    default:
      return `${FREQUENCIES[s.frequency]}, el ${WEEKDAYS[s.dayOfWeek].toLowerCase()} ${at}`;
  }
}

const CONFIG_HELP = 'Pide a quien administra los secretos del despliegue que la agregue y vuelva a desplegar la API.';

/** Mensaje claro del estado del correo a partir de `emailStatus` y las claves que faltan (nunca valores). */
export function emailStatusText(status: string, missing: string[]): { ok: boolean; text: string } {
  const keys = missing.join(', ');
  switch (status) {
    case 'Ready':
      return { ok: true, text: 'El correo está listo: se enviará a los destinatarios indicados.' };
    case 'NoRecipients':
      return {
        ok: false,
        text: 'El correo está configurado, pero no hay destinatarios: agrega al menos un correo o activa «Enviar también a los usuarios del cliente».',
      };
    case 'FileProvider':
      return {
        ok: false,
        text: 'El proveedor de correo es «File»: solo guarda archivos .eml y no envía nada. Configura Radar__Email__Provider=SendGrid.',
      };
    case 'NotEnabled':
      return { ok: false, text: `El envío de correo está desactivado. Falta: ${keys || 'Radar__Email__Enabled'}. ${CONFIG_HELP}` };
    case 'UnknownProvider':
      return { ok: false, text: `El proveedor de correo no es válido. Revisa: ${keys || 'Radar__Email__Provider'}. ${CONFIG_HELP}` };
    case 'MissingPortalBaseUrl':
      return {
        ok: false,
        text: `Los enlaces del correo no abrirían el portal: falta su dirección pública https (${keys || 'Radar__Email__PortalBaseUrl'}). ${CONFIG_HELP}`,
      };
    default:
      return { ok: false, text: `Falta configurar el correo: ${keys || 'Radar__Email__*'}. ${CONFIG_HELP}` };
  }
}