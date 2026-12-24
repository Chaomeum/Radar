import {
  ChangeDetectionStrategy,
  Component,
  effect,
  inject,
  input,
  output,
  signal,
  untracked,
} from '@angular/core';
import { RouterLink } from '@angular/router';
import { RadarApi, type UiError, uiError } from '../../core/api/radar-api';
import { FechaPipe } from '../../core/format/radar-date';
import { ErrorBanner } from '../../core/ui/error-banner';
import { SCREENING_STATUS, label } from '../../entities/labels';
import type { ScreeningPage, Supplier } from '../../entities/radar.models';
import { Dialog, EmptyState, Pager, ReportDownloads, RowAction, RowActions, rangeLabel } from '../../shared/ui';

/** Historial paginado de las búsquedas de un tercero, con descarga del reporte de cada una. */
@Component({
  selector: 'app-supplier-history-dialog',
  imports: [Dialog, EmptyState, Pager, ErrorBanner, FechaPipe, RouterLink, RowAction, RowActions],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <ui-dialog
      [heading]="'Historial de búsquedas · ' + supplier().name"
      width="min(900px, 100%)"
      (closed)="closed.emit()"
    >
      @if (error(); as failure) {
        <app-error-banner [error]="failure" [retryable]="true" (retry)="load(0)" />
      }
      @if (reports.failed(); as failure) {
        <app-error-banner [error]="failure" />
      }
      @if (loading()) {
        <ui-empty-state [live]="true">Cargando…</ui-empty-state>
      } @else if (!data()?.content?.length) {
        <ui-empty-state>Este tercero aún no tiene búsquedas.</ui-empty-state>
      } @else {
        <div class="data-table"><div class="scroll">
          <table aria-label="Historial de búsquedas">
            <thead>
              <tr>
                <th scope="col">Fecha</th>
                <th scope="col">Tipo</th>
                <th scope="col">Estado</th>
                <th scope="col">Usuario</th>
                <th scope="col" class="actions">Acciones</th>
              </tr>
            </thead>
            <tbody>
              @for (row of data()!.content; track row.id) {
                <tr>
                  <td class="name">
                    <a [routerLink]="['/busquedas', row.id]" (click)="closed.emit()">{{
                      row.requestedAt | fecha: 'datetime'
                    }}</a>
                  </td>
                  <td>{{ row.origin === 'Automatic' ? 'Automática' : 'Manual' }}</td>
                  <td>
                    <span class="badge" [class]="tone(row.status)">{{ status(row.status) }}</span>
                  </td>
                  <td class="muted">{{ row.requestedBy || '—' }}</td>
                  <td class="actions">
                    <ui-row-actions [label]="'Acciones de la búsqueda del ' + (row.requestedAt | fecha: 'datetime')">
                      <ui-row-action
                        icon="download"
                        label="Descargar reporte PDF"
                        hint="El reporte estará disponible al terminar la búsqueda"
                        [ariaLabel]="'Descargar reporte PDF de ' + supplier().name"
                        [disabled]="row.status !== 'Completed' || reports.busy() !== null"
                        (run)="reports.download(row.id)"
                      />
                    </ui-row-actions>
                  </td>
                </tr>
              }
            </tbody>
          </table>
        </div></div>
        <ui-pager
          [label]="range()"
          [page]="data()!.page.number"
          [pages]="data()!.page.totalPages"
          [size]="size()"
          (sizeChange)="onSize($event)"
          (step)="load(data()!.page.number + $event)"
        />
      }
      <div class="bar">
        <button type="button" class="btn" (click)="closed.emit()">Cerrar</button>
      </div>
    </ui-dialog>
  `,
})
export class SupplierHistoryDialog {
  private readonly api = inject(RadarApi);
  protected readonly reports = new ReportDownloads(this.api);
  readonly supplier = input.required<Supplier>();
  readonly closed = output<void>();

  protected readonly size = signal(10);
  protected readonly data = signal<ScreeningPage | null>(null);
  protected readonly loading = signal(true);
  protected readonly error = signal<UiError | null>(null);

  constructor() {
    effect(() => {
      this.supplier();
      untracked(() => void this.load(0));
    });
  }

  protected tone(value: string): string {
    return SCREENING_STATUS[value as keyof typeof SCREENING_STATUS]?.tone ?? 'neutral';
  }

  protected status(value: string): string {
    return label(SCREENING_STATUS, value as never);
  }

  protected range(): string {
    const page = this.data()?.page;
    return rangeLabel(
      page ? page.number * page.size : 0,
      page?.size ?? 0,
      page?.totalElements ?? 0,
      'búsquedas',
    );
  }

  protected onSize(size: number): void {
    this.size.set(size);
    void this.load(0);
  }

  protected async load(page: number): Promise<void> {
    this.loading.set(true);
    this.error.set(null);
    try {
      this.data.set(await this.api.supplierScreenings(this.supplier().id, page, this.size()));
    } catch (e) {
      this.error.set(uiError(e));
    } finally {
      this.loading.set(false);
    }
  }
}
