import type { SourceAdmin, SourceInfo } from '../../entities/radar.models';

export { isInternational } from '../../entities/source-applicability';

/** Convierte una fuente del endpoint de administración (inactiva) al modelo de la lista. */
export function fromAdmin(source: SourceAdmin): SourceInfo {
  return {
    code: source.code,
    name: source.name,
    description: source.description,
    country: source.country,
    category: source.category,
    subjectTypes: source.subjectTypes ?? [],
    requirements: [],
    executionProfile: source.executionProfile ?? '',
    cacheTtlHours: source.cacheTtlHours ?? 0,
    timeoutSeconds: source.timeoutSeconds ?? 0,
    updatedAt: source.updatedAt ?? '',
    selected: false,
    isActive: false,
  };
}
