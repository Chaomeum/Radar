import type { SourceInfo, SubjectType } from './radar.models';

export type NotApplicableReason = 'subjectType' | 'country' | 'document';

export interface NotApplicable {
  source: SourceInfo;
  reason: NotApplicableReason;
}

export interface Applicability {
  applicable: SourceInfo[];
  notApplicable: NotApplicable[];
}

export const NOT_APPLICABLE_REASON: Record<NotApplicableReason, string> = {
  subjectType: 'No aplica a este tipo de persona',
  country: 'Solo consulta sujetos de otro país',
  document: 'Falta el número de documento',
};

/** Una fuente sin país, o con el ámbito "INT", es internacional. */
export function isInternational(source: Pick<SourceInfo, 'country'>): boolean {
  return !source.country || source.country === 'INT';
}

/** A quién aplica la fuente: «Ambas», «Persona natural» o «Persona jurídica» ('' si no declara tipos). */
export function appliesTo(source: Pick<SourceInfo, 'subjectTypes'>): string {
  const types = source.subjectTypes ?? [];
  if (types.includes('Person') && types.includes('Company')) {
    return 'Ambas';
  }
  if (types.includes('Person')) {
    return 'Persona natural';
  }
  return types.includes('Company') ? 'Persona jurídica' : '';
}

/** La fuente busca por documento: sin él, el servidor la omite. */
export function needsDocument(source: Pick<SourceInfo, 'requirements'>): boolean {
  return (source.requirements ?? []).some((r) => r.field === 'taxId');
}

/**
 * Qué fuentes consultaría el servidor para este sujeto. Replica `SearchPlanner` (tipo, país, documento);
 * no valida el dígito verificador del documento: el servidor lo hace y lo informa como «omitida».
 */
export function applicability(
  sources: readonly SourceInfo[],
  subject: { type: SubjectType; country: string; taxId: string },
): Applicability {
  const applicable: SourceInfo[] = [];
  const notApplicable: NotApplicable[] = [];
  const country = subject.country.trim().toUpperCase();
  for (const source of sources) {
    const reason = reasonFor(source, subject.type, country, subject.taxId.trim() !== '');
    if (reason) {
      notApplicable.push({ source, reason });
    } else {
      applicable.push(source);
    }
  }
  return { applicable, notApplicable };
}

function reasonFor(
  source: SourceInfo,
  type: SubjectType,
  country: string,
  hasDocument: boolean,
): NotApplicableReason | null {
  if (!source.subjectTypes.includes(type)) {
    return 'subjectType';
  }
  if (!isInternational(source) && country !== source.country?.toUpperCase()) {
    return 'country';
  }
  return needsDocument(source) && !hasDocument ? 'document' : null;
}
