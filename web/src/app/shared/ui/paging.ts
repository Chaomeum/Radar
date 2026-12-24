import { signal } from '@angular/core';
import { PAGE_SIZES } from './pager';

/** Texto de rango de una página, p. ej. «Mostrando 1 a 10 de 42 resultados». `start` es el índice (base 0) de la primera fila. */
export function rangeLabel(start: number, pageSize: number, total: number, noun: string): string {
  if (total === 0) {
    return 'Sin resultados';
  }
  return `Mostrando ${start + 1} a ${Math.min(start + pageSize, total)} de ${total} ${noun}`;
}

/** Cantidad de páginas (mínimo 1) para un total de filas. */
export function pageCount(total: number, pageSize: number): number {
  return Math.max(1, Math.ceil(total / pageSize));
}

/** Ajusta un número de página (base 0) al rango válido. */
export function clampPage(page: number, pages: number): number {
  return Math.min(Math.max(page, 0), pages - 1);
}

/** Una página de filas ya recortada, con lo que `ui-pager` necesita (`page` es de base 0). */
export interface PageView<T> {
  rows: T[];
  page: number;
  pages: number;
  size: number;
  label: string;
}

/**
 * Estado de paginación en cliente para una o varias tablas de una página (una clave por tabla).
 * Úsalo con catálogos pequeños que ya llegan completos; las listas grandes se paginan en el servidor.
 */
export class PagingState {
  private readonly state = signal<Record<string, { page: number; size: number }>>({});

  constructor(private readonly defaultSize = PAGE_SIZES[0]) {}

  /** Recorta `items` a la página actual de la tabla `key`, ajustando la página al rango válido. */
  view<T>(key: string, items: readonly T[], noun: string): PageView<T> {
    const { page, size } = this.state()[key] ?? { page: 0, size: this.defaultSize };
    const pages = pageCount(items.length, size);
    const current = clampPage(page, pages);
    const start = current * size;
    return {
      rows: items.slice(start, start + size),
      page: current,
      pages,
      size,
      label: rangeLabel(start, size, items.length, noun),
    };
  }

  /** Cambia las filas por página y vuelve a la primera. */
  setSize(key: string, size: number): void {
    this.state.update((s) => ({ ...s, [key]: { page: 0, size } }));
  }

  /** Mueve la tabla `key` a la página anterior (-1) o siguiente (1) respecto de la que muestra `view`. */
  step(key: string, delta: -1 | 1, view: Pick<PageView<unknown>, 'page' | 'size'>): void {
    this.state.update((s) => ({ ...s, [key]: { page: Math.max(0, view.page + delta), size: view.size } }));
  }

  /** Vuelve a la primera página, p. ej. al cambiar un filtro. */
  reset(key: string): void {
    this.state.update((s) => (key in s ? { ...s, [key]: { ...s[key], page: 0 } } : s));
  }
}