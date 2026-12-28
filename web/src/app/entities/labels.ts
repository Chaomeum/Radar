import type {
  EmailDelivery,
  RiskLevel,
  ScreeningStatus,
  SearchStatus,
  SourceCategory,
  SubjectType,
} from './radar.models';

export type Tone = 'success' | 'danger' | 'warning' | 'info' | 'neutral';

/** Estado de un correo de resumen del monitoreo (página Notificaciones y pestaña Correo de la campana). */
export const EMAIL_STATUS: Record<EmailDelivery['status'], { label: string; tone: Tone }> = {
  Pending: { label: 'Pendiente', tone: 'info' },
  Sent: { label: 'Enviado', tone: 'success' },
  Failed: { label: 'No enviado', tone: 'danger' },
};

export const SCREENING_STATUS: Record<ScreeningStatus, { label: string; tone: Tone }> = {
  Pending: { label: 'Pendiente', tone: 'neutral' },
  Running: { label: 'En curso', tone: 'info' },
  Completed: { label: 'Completada', tone: 'success' },
  CompletedWithErrors: { label: 'Completada con errores', tone: 'warning' },
};

export const SEARCH_STATUS: Record<SearchStatus, { label: string; tone: Tone }> = {
  Pending: { label: 'Pendiente', tone: 'neutral' },
  Running: { label: 'En curso', tone: 'info' },
  Completed: { label: 'Completada', tone: 'success' },
  Failed: { label: 'Fallida', tone: 'danger' },
  Expired: { label: 'Expirada', tone: 'warning' },
  Skipped: { label: 'Omitida', tone: 'neutral' },
};

export const RISK_LEVEL: Record<RiskLevel, { label: string; tone: Tone }> = {
  None: { label: 'Sin severidad asignada', tone: 'neutral' },
  Low: { label: 'Riesgo bajo', tone: 'info' },
  Medium: { label: 'Riesgo medio', tone: 'warning' },
  High: { label: 'Riesgo alto', tone: 'danger' },
};

export const SOURCE_CATEGORY: Record<SourceCategory, string> = {
  Sanctions: 'Sanciones',
  Tax: 'Tributario',
  Judicial: 'Judicial',
  Regulatory: 'Regulatorio',
  AdverseMedia: 'Medios adversos',
};

export const SUBJECT_TYPE: Record<SubjectType, string> = {
  Company: 'Persona jurídica',
  Person: 'Persona natural',
};

/** Cómo se ejecuta una fuente (`executionProfile` de la API); un perfil nuevo se muestra tal cual. */
export const EXECUTION_PROFILE: Record<string, { label: string }> = {
  Http: { label: 'HTTP' },
  Browser: { label: 'Navegador' },
  Python: { label: 'Python' },
  Slow: { label: 'HTTP lento' },
};

export const INVOLVEMENT: Record<string, { label: string; description: string }> = {
  Sentenced: {
    label: 'Sentenciado',
    description: 'La nota dice que ya hubo una condena, sanción o multa firme contra el sujeto.',
  },
  Accused: {
    label: 'Acusado',
    description: 'Hay una acusación, denuncia o proceso formal en su contra, aún sin condena.',
  },
  Investigated: {
    label: 'Investigado',
    description: 'Está bajo investigación, allanamiento, detención o pesquisa de una autoridad.',
  },
  Victim: {
    label: 'Víctima',
    description:
      'El sujeto aparece como afectado o perjudicado, no como responsable. No cuenta como adverso.',
  },
  Mentioned: {
    label: 'Mencionado',
    description: 'El sujeto aparece en la nota, pero sin una participación clara en el hecho.',
  },
};

export const SEVERITY: Record<string, { label: string; tone: Tone; description: string }> = {
  Low: {
    label: 'Riesgo bajo',
    tone: 'success',
    description:
      'Hecho menor, antiguo o con relación débil. Conviene registrarlo, sin acción inmediata.',
  },
  Medium: {
    label: 'Riesgo medio',
    tone: 'warning',
    description: 'Hecho relevante que merece revisión del analista antes de decidir.',
  },
  High: {
    label: 'Riesgo alto',
    tone: 'danger',
    description:
      'Hecho grave (por ejemplo corrupción, lavado de activos o sanciones). Requiere atención prioritaria.',
  },
  Critical: {
    label: 'Riesgo crítico',
    tone: 'danger',
    description: 'Hecho de máxima gravedad que requiere escalar de inmediato.',
  },
};

export const LEGEND_SEVERITIES = ['High', 'Medium', 'Low'];
export const LEGEND_INVOLVEMENTS = ['Sentenced', 'Accused', 'Investigated', 'Mentioned', 'Victim'];

export const REQUIREMENT_FIELD: Record<string, string> = {
  taxId: 'Documento (RUC)',
  country: 'País',
  name: 'Nombre',
};

export function label<T extends { label: string }>(
  map: Record<string, T>,
  key: string | null | undefined,
): string {
  return key ? (map[key]?.label ?? key) : '—';
}

export function tone<T extends { tone: Tone }>(
  map: Record<string, T>,
  key: string | null | undefined,
): Tone {
  return (key && map[key]?.tone) || 'neutral';
}

export function isInProgress(status: ScreeningStatus | undefined): boolean {
  return status === 'Pending' || status === 'Running';
}

export function formatDuration(requestedAt: string, completedAt: string | null): string {
  if (!completedAt) {
    return '—';
  }
  const seconds = Math.max(
    0,
    Math.round((Date.parse(completedAt) - Date.parse(requestedAt)) / 1000),
  );
  return seconds < 60 ? `${seconds} s` : `${Math.floor(seconds / 60)} min ${seconds % 60} s`;
}

const EVIDENCE_EXTENSIONS: Record<string, string> = {
  html: 'html',
  pdf: 'pdf',
  png: 'png',
  screenshot: 'png',
  json: 'json',
};

export function evidenceFileName(kind: string, id: string): string {
  const ext = EVIDENCE_EXTENSIONS[kind.toLowerCase()] ?? 'bin';
  return `evidencia-${id}.${ext}`;
}
