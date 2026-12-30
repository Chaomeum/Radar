import type { SearchScope, SourceInfo, SubjectType } from './radar.models';

export type NotApplicableReason =
  'subjectType' | 'country' | 'document' | 'invalidDocument' | 'restricted';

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
  restricted: 'La fuente mantiene la restricción de país',
  invalidDocument: 'El documento no supera la validación de la fuente',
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

/** Misma normalización y dígito de control que TaxIds.IsValidPeruRuc en la API. */
function validRuc(id: string): boolean {
  if (!/^(10|15|16|17|20)\d{9}$/.test(id)) return false;
  const sum = [5, 4, 3, 2, 7, 6, 5, 4, 3, 2].reduce((total, w, i) => total + w * Number(id[i]), 0);
  return (11 - (sum % 11)) % 10 === Number(id[10]);
}

export function applicability(
  sources: readonly SourceInfo[],
  subject: { type: SubjectType; country: string; taxId: string },
  scope: SearchScope = 'Recommended',
): Applicability {
  const applicable: SourceInfo[] = [];
  const notApplicable: NotApplicable[] = [];
  const country = subject.country.trim().toUpperCase();
  const document = subject.taxId.replace(/[\s./-]/g, '');
  for (const source of sources) {
    const reason = reasonFor(source, subject.type, country, document, scope);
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
  document: string,
  scope: SearchScope,
): NotApplicableReason | null {
  if (!source.subjectTypes.includes(type)) {
    return 'subjectType';
  }
  if (!isInternational(source) && country !== source.country?.toUpperCase()) {
    if (!country || scope === 'Recommended') return 'country';
    if (!source.allowsForeignName || needsDocument(source)) return 'restricted';
  }
  if (!needsDocument(source)) return null;
  if (!document) return 'document';
  if (source.taxIdChecksum && (source.taxIdChecksum !== 'pe-ruc' || !validRuc(document))) {
    return 'invalidDocument';
  }
  return null;
}
