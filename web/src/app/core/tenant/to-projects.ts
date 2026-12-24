import type { ApplicationAdmin, TenantAdmin } from '../../entities/radar.models';
import type { ProjectOption } from './tenant.service';

/** Proyectos activos con sus clientes activos, a partir de la administración; el logo sale de la lista de clientes. */
export function toProjects(
  applications: readonly ApplicationAdmin[],
  tenants: readonly TenantAdmin[] = [],
): ProjectOption[] {
  const logos = new Map(tenants.map((t) => [t.code, t.logoVersion ?? null]));
  return applications
    .filter((a) => a.isActive)
    .map((a) => ({
      code: a.code,
      name: a.name,
      color: a.color ?? null,
      tenants: a.tenants
        .filter((t) => t.isActive)
        .map(({ code, name }) => ({ code, name, logoVersion: logos.get(code) ?? null })),
    }));
}
