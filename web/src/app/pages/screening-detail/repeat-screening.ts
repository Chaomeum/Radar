import type { Screening, CreateScreeningRequest, SearchScope } from '../../entities/radar.models';

export const SCOPE_LABEL: Record<SearchScope, string> = {
  Recommended: 'Recomendada',
  Exhaustive: 'Exhaustiva',
  Custom: 'Personalizada',
};

export function repeatScreening(screening: Screening): CreateScreeningRequest {
  const subject = screening.subject;
  return {
    subject: {
      name: subject.name,
      type: subject.type,
      country: subject.country,
      ...(subject.taxId ? { taxId: subject.taxId } : {}),
      ...(subject.documentType ? { documentType: subject.documentType } : {}),
    },
    ...(screening.scope ? { scope: screening.scope } : {}),
    ...(screening.scope === 'Custom'
      ? {
          sources: [...screening.searches, ...(screening.notApplicable ?? [])].map(
            (item) => item.source,
          ),
        }
      : {}),
    refresh: true,
  };
}
