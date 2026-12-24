import { Injectable, inject, signal } from '@angular/core';
import { RadarApi } from '../api/radar-api';

/**
 * Logos de clientes como URL locales (`blob:`). La imagen viene de la API con el token del usuario, así que no puede
 * ir en `<img src>` directo. Cada versión se pide una vez; al llegar una nueva se libera la anterior del mismo cliente.
 */
@Injectable({ providedIn: 'root' })
export class TenantLogos {
  private readonly api = inject(RadarApi);
  private readonly urls = signal<ReadonlyMap<string, string>>(new Map());
  private readonly requested = new Set<string>();
  /** Última versión cargada de cada cliente. */
  private readonly loaded = new Map<string, string>();

  /** URL del logo; `null` si el cliente no tiene, mientras carga o si falla: en esos casos se ve el sello. */
  src(code: string, version: string | null | undefined): string | null {
    if (!code || !version) {
      return null;
    }
    const key = `${code}@${version}`;
    if (!this.requested.has(key)) {
      this.requested.add(key);
      void this.fetch(code, key);
    }
    return this.urls().get(key) ?? null;
  }

  private async fetch(code: string, key: string): Promise<void> {
    let url: string;
    try {
      url = URL.createObjectURL(await this.api.tenantLogo(code));
    } catch {
      return;
    }
    const next = new Map(this.urls());
    const previous = this.loaded.get(code);
    if (previous && previous !== key) {
      URL.revokeObjectURL(next.get(previous) ?? '');
      next.delete(previous);
      // Si aún se pide (respuestas en desorden), se vuelve a cargar.
      this.requested.delete(previous);
    }
    next.set(key, url);
    this.loaded.set(code, key);
    this.urls.set(next);
  }
}
