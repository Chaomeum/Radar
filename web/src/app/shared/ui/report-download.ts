import { ChangeDetectionStrategy, Component, inject, input, signal } from '@angular/core';
import { RadarApi, type UiError, uiError } from '../../core/api/radar-api';
import { IconButton } from './icon-button';

/**
 * Descarga del PDF de `GET /screenings/{id}/report.pdf` con su estado: la búsqueda que se está bajando y si falló.
 * Lo usan `ui-report-download` y las acciones de fila de las tablas de búsquedas.
 */
export class ReportDownloads {
  /** Id de la búsqueda cuyo reporte se está bajando, o null. */
  readonly busy = signal<string | null>(null);
  /** Error de la última descarga, o null. */
  readonly failed = signal<UiError | null>(null);

  constructor(private readonly api: RadarApi) {}

  async download(screeningId: string): Promise<void> {
    this.busy.set(screeningId);
    this.failed.set(null);
    try {
      const blob = await this.api.screeningReport(screeningId);
      const url = URL.createObjectURL(blob);
      const anchor = document.createElement('a');
      anchor.href = url;
      anchor.download = `reporte-${screeningId.slice(0, 8)}.pdf`;
      anchor.click();
      URL.revokeObjectURL(url);
    } catch (e) {
      this.failed.set(uiError(e));
    } finally {
      this.busy.set(null);
    }
  }
}

/** Botón «Descargar reporte» de una búsqueda. Queda deshabilitado mientras la búsqueda no termina (`available` falso). */
@Component({
  selector: 'ui-report-download',
  imports: [IconButton],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <button
      type="button"
      uiIconButton="download"
      [disabled]="!available() || reports.busy() !== null"
      [attr.title]="
        available()
          ? 'Descargar reporte PDF'
          : 'El reporte estará disponible al terminar la búsqueda'
      "
      [attr.aria-label]="'Descargar reporte PDF de ' + subject()"
      (click)="reports.download(screeningId())"
    ></button>
    @if (reports.failed()) {
      <span class="failed" role="alert">No se pudo descargar el reporte.</span>
    }
  `,
  styles: `
    :host {
      display: inline-block;
    }
    .failed {
      color: var(--danger, var(--text));
      font-size: 0.75rem;
    }
  `,
})
export class ReportDownload {
  protected readonly reports = new ReportDownloads(inject(RadarApi));

  /** Nombre del tercero, para el nombre accesible del botón. */
  readonly subject = input.required<string>();
  /** Id de la búsqueda de la que se baja el reporte. */
  readonly screeningId = input.required<string>();
  /** Falso mientras la búsqueda no terminó. */
  readonly available = input(true);
}
