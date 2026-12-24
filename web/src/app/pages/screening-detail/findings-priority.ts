import type { Finding } from '../../entities/radar.models';

const RANK: Record<string, number> = { Low: 1, Medium: 2, High: 3 };

/** Orden de gravedad: sin severidad = 0, Low = 1, Medium = 2, High = 3. */
export const severityRank = (severity: string | null): number =>
  severity ? (RANK[severity] ?? 0) : 0;

export type MergedFinding = Finding & { categories: string[] };

/**
 * Une los hallazgos de medios adversos que son la misma nota (mismo enlace y descripción) pero se emitieron una vez
 * por categoría: queda una sola fila con todas las categorías y la severidad más alta.
 */
export function mergeByNote(findings: readonly Finding[]): MergedFinding[] {
  const merged: MergedFinding[] = [];
  const byNote = new Map<string, MergedFinding>();
  for (const f of findings) {
    const key = f.riskCategory && f.url ? `${f.url}|${f.description ?? ''}` : null;
    const existing = key ? byNote.get(key) : undefined;
    if (existing) {
      if (f.riskCategory && !existing.categories.includes(f.riskCategory)) {
        existing.categories.push(f.riskCategory);
      }
      if (severityRank(f.severity) > severityRank(existing.severity)) {
        existing.severity = f.severity;
      }
      continue;
    }
    const item: MergedFinding = { ...f, categories: f.riskCategory ? [f.riskCategory] : [] };
    merged.push(item);
    if (key) {
      byNote.set(key, item);
    }
  }
  return merged;
}

/** Hallazgos de más a menos graves; a igual gravedad conserva el orden recibido. */
export const sortBySeverity = <T extends Finding>(findings: readonly T[]): T[] =>
  [...findings].sort((a, b) => severityRank(b.severity) - severityRank(a.severity));

export const topSeverity = (findings: readonly Finding[]): number =>
  findings.reduce((top, f) => Math.max(top, severityRank(f.severity)), 0);

/** Cantidad de hallazgos por severidad, de la más grave a la menos grave (omite las vacías). */
export function countBySeverity(
  findings: readonly Finding[],
): { severity: string; count: number }[] {
  const counts = new Map<string, number>();
  for (const f of findings) {
    if (f.severity) {
      counts.set(f.severity, (counts.get(f.severity) ?? 0) + 1);
    }
  }
  return [...counts]
    .map(([severity, count]) => ({ severity, count }))
    .sort((a, b) => severityRank(b.severity) - severityRank(a.severity));
}
