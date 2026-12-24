import { Injectable, signal } from '@angular/core';

/**
 * Banderas de visualización que el despliegue fija en `config.json` (variables `RADAR_*` del contenedor web).
 * Por defecto todo lo que está oculto «para la demo» sigue oculto; ver README, «Banderas del portal».
 */
@Injectable({ providedIn: 'root' })
export class PortalFlags {
  /** Muestra «Evidencia» y «Seguimiento» en el detalle de una búsqueda. `showEvidenceAndFollowUp` en config.json. */
  readonly showEvidenceAndFollowUp = signal(false);
  /** Destino de «Más ayuda» en el panel «Ayuda» (`helpUrl`); sin valor, esa sección no aparece. */
  readonly helpUrl = signal<string | null>(null);
  /** Destino de «Enviar comentarios» (`feedbackUrl`, https: o mailto:); sin valor, la opción no aparece. */
  readonly feedbackUrl = signal<string | null>(null);

  /** Nunca rechaza: sin config.json válido las banderas quedan en su valor por defecto. */
  async load(): Promise<void> {
    try {
      const response = await fetch(new URL('config.json', document.baseURI));
      const config = (await response.json()) as {
        showEvidenceAndFollowUp?: unknown;
        helpUrl?: unknown;
        feedbackUrl?: unknown;
      };
      this.showEvidenceAndFollowUp.set(
        config.showEvidenceAndFollowUp === true || config.showEvidenceAndFollowUp === 'true',
      );
      this.helpUrl.set(linkOrNull(config.helpUrl));
      this.feedbackUrl.set(linkOrNull(config.feedbackUrl));
    } catch {
      this.showEvidenceAndFollowUp.set(false);
      this.helpUrl.set(null);
      this.feedbackUrl.set(null);
    }
  }
}

/** Solo enlaces absolutos https: o mailto:; cualquier otro valor (vacío, javascript:, relativo) se descarta. */
function linkOrNull(value: unknown): string | null {
  if (typeof value !== 'string' || !value.trim()) {
    return null;
  }
  try {
    const url = new URL(value.trim());
    return url.protocol === 'https:' || url.protocol === 'mailto:' ? url.href : null;
  } catch {
    return null;
  }
}
