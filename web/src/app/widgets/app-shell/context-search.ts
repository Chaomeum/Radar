import type { ProjectOption, TenantOption } from '../../core/tenant/tenant.service';

/** Máximo de clientes que muestra una búsqueda; el resto se alcanza afinando el texto. */
export const SEARCH_LIMIT = 40;

/** Un resultado de búsqueda del selector de contexto. */
export type ContextHit =
  | { kind: 'client'; app: ProjectOption; client: TenantOption }
  | { kind: 'app'; app: ProjectOption };

/** Texto en un fragmento coincidente y lo que lo rodea, para resaltar sin `innerHTML`. */
export interface Highlight {
  pre: string;
  hit: string;
  post: string;
}

/** Minúsculas y sin tildes, carácter a carácter: conserva las posiciones del texto original. */
export const fold = (text: string): string =>
  Array.from(text, (c) => c.normalize('NFD')[0].toLowerCase()).join('');

export function highlight(text: string, query: string): Highlight {
  const q = fold(query.trim());
  const at = q ? fold(text).indexOf(q) : -1;
  return at < 0
    ? { pre: text, hit: '', post: '' }
    : {
        pre: text.slice(0, at),
        hit: text.slice(at, at + q.length),
        post: text.slice(at + q.length),
      };
}

/**
 * Clientes cuyo nombre o código coincide (para EY también por nombre de la aplicación) y, para EY, las aplicaciones
 * que coinciden. Sin texto, todos los clientes.
 */
export function searchContexts(
  projects: readonly ProjectOption[],
  query: string,
  ey: boolean,
): ContextHit[] {
  const q = fold(query.trim());
  const clients: ContextHit[] = projects
    .flatMap((app) => app.tenants.map((client) => ({ kind: 'client' as const, app, client })))
    .filter(
      ({ app, client }) =>
        !q ||
        fold(client.name).includes(q) ||
        fold(client.code).includes(q) ||
        (ey && fold(app.name).includes(q)),
    )
    .slice(0, SEARCH_LIMIT);
  const apps: ContextHit[] =
    ey && q
      ? projects.filter((app) => fold(app.name).includes(q)).map((app) => ({ kind: 'app', app }))
      : [];
  return [...clients, ...apps];
}
