import { Component, effect, inject, input, signal, untracked } from '@angular/core';
import { RouterLink } from '@angular/router';
import { RadarApi, type UiError, uiError } from '../../core/api/radar-api';
import { FechaPipe } from '../../core/format/radar-date';
import { ErrorBanner } from '../../core/ui/error-banner';
import { RISK_LEVEL, type Tone, label } from '../../entities/labels';
import type {
  MonitoringRun,
  SupplierChange,
  SupplierChangeKind,
  SupplierChangePage,
} from '../../entities/radar.models';
import {
  EmptyState,
  FilterBar,
  FilterDrawer,
  FilterField,
  LatestRequest,
  Pager,
  rangeLabel,
} from '../../shared/ui';

const KINDS: Record<SupplierChangeKind, { label: string; tone: Tone }> = {
  Pending: { label: 'En curso', tone: 'neutral' },
  Baseline: { label: 'Primera revisión', tone: 'info' },
  NewFindings: { label: 'Hallazgos nuevos', tone: 'danger' },
  Changed: { label: 'Cambió', tone: 'warning' },
  Unchanged: { label: 'Sin cambios', tone: 'success' },
  Failed: { label: 'Falló', tone: 'danger' },
};

/** Proveedores de una revisión de monitoreo con su tipo de cambio, filtrable y paginado. */
@Component({
  selector: 'app-monitoring-changes',
  imports: [RouterLink, FechaPipe, ErrorBanner, EmptyState, Pager, FilterBar, FilterDrawer, FilterField],
  template: `
    <div class="table-card">
      <h2 id="changes-title" class="card-title">Proveedores de la revisión del {{ run().startedAt | fecha }}</h2>
      @if (error(); as failure) {
        <app-error-banner [error]="failure" [retryable]="true" (retry)="load(0)" />
      }
      <div class="card-filters">
        <ui-filter-bar>
          <ui-filter-drawer [count]="kind() ? 1 : 0" (cleared)="setKind('')">
            <ui-filter-field label="Tipo de cambio" controlId="mc-kind">
              <select
                id="mc-kind"
                [value]="kind()"
                (change)="setKind($any($event.target).value)"
              >
                <option value="">Todos</option>
                @for (k of kindOptions; track k.value) {
                  <option [value]="k.value">{{ k.label }}</option>
                }
              </select>
            </ui-filter-field>
          </ui-filter-drawer>
        </ui-filter-bar>
      </div>      @if (!data()?.content?.length) {
        <ui-empty-state>No hay proveedores con ese filtro.</ui-empty-state>
      } @else {
        <div class="scroll">
          <table aria-labelledby="changes-title">
            <thead>
              <tr>
                <th scope="col">Proveedor</th>
                <th scope="col">Cambio</th>
                <th scope="col">Riesgo antes</th>
                <th scope="col">Riesgo ahora</th>
                <th scope="col">Nuevos</th>
                <th scope="col">Resueltos</th>
                <th scope="col">Más graves</th>
                <th scope="col">Búsqueda</th>
              </tr>
            </thead>
            <tbody>
              @for (change of data()!.content; track change.supplierId) {
                <tr>
                  <td class="name">
                    <strong>{{ change.supplierName }}</strong>
                  </td>
                  <td>
                    <span class="badge" [class]="kindTone(change)">{{ kindLabel(change) }}</span>
                    @if (change.errorCode === 'COVERAGE_NOT_COMPARABLE') {
                      <p>Cobertura no comparable. No se infieren cierres.</p>
                    } @else if (change.errorCode === 'UNVERIFIED_CANDIDATE_MISSING') {
                      <p>Una coincidencia sin identidad verificada ya no aparece. Queda fuera de los cierres.</p>
                    }
                  </td>
                  <td>{{ risk(change.previousRiskLevel) }}</td>
                  <td>{{ risk(change.riskLevel) }}</td>
                  <td>{{ change.newCount }}</td>
                  <td>
                    {{ change.errorCode === 'COVERAGE_NOT_COMPARABLE' ? '—' : change.resolvedCount }}
                  </td>
                  <td>{{ change.severityIncreasedCount }}</td>
                  <td>
                    @if (change.screeningId; as id) {
                      <a [routerLink]="['/busquedas', id]">Ver búsqueda</a>
                    } @else {
                      <span class="muted">—</span>
                    }
                  </td>
                </tr>
              }
            </tbody>
          </table>
        </div>
        <ui-pager
          [label]="range()"
          [page]="data()!.page.number"
          [pages]="data()!.page.totalPages"
          [size]="size()"
          (sizeChange)="onSize($event)"
          (step)="go($event)"
        />
      }
    </div>
  `,
  styles: `
    .card-filters {
      padding: var(--space-3) var(--space-5) 0;
    }
    .card-filters ui-filter-bar {
      margin-bottom: var(--space-3);
    }
  `,
})
export class MonitoringChanges {
  private readonly api = inject(RadarApi);
  readonly run = input.required<MonitoringRun>();

  protected readonly kindOptions = (Object.keys(KINDS) as SupplierChangeKind[])
    .filter((value) => value !== 'Pending')
    .map((value) => ({ value, label: KINDS[value].label }));
  protected readonly data = signal<SupplierChangePage | null>(null);
  protected readonly size = signal(10);
  protected readonly kind = signal<SupplierChangeKind | ''>('');
  protected readonly error = signal<UiError | null>(null);
  private readonly latest = new LatestRequest();

  constructor() {
    effect(() => {
      this.run();
      untracked(() => void this.load(0));
    });
  }

  protected kindLabel(change: SupplierChange): string {
    if (change.kind === 'Baseline' && change.errorCode === 'UNVERIFIED_CANDIDATE_MISSING') {
      return 'Revisar identidad';
    }
    if (change.kind === 'Baseline' && change.errorCode === 'COVERAGE_NOT_COMPARABLE') {
      return 'Nueva referencia';
    }
    return KINDS[change.kind].label;
  }

  protected kindTone(change: SupplierChange): string {
    return KINDS[change.kind].tone;
  }

  protected risk(level: SupplierChange['riskLevel']): string {
    return level ? label(RISK_LEVEL, level) : '—';
  }

  protected range(): string {
    const page = this.data()?.page;
    return rangeLabel(
      page ? page.number * page.size : 0,
      page?.size ?? 0,
      page?.totalElements ?? 0,
      'proveedores',
    );
  }

  protected setKind(kind: SupplierChangeKind | ''): void {
    this.kind.set(kind);
    void this.load(0);
  }

  protected onSize(size: number): void {
    this.size.set(size);
    void this.load(0);
  }

  protected go(delta: -1 | 1): void {
    void this.load((this.data()?.page.number ?? 0) + delta);
  }

  protected async load(page: number): Promise<void> {
    this.error.set(null);
    try {
      const result = await this.latest.run((signal) =>
        this.api.monitoringChanges(this.run().id, page, this.size(), this.kind(), signal),
      );
      if (result) {
        this.data.set(result);
      }
    } catch (e) {
      this.error.set(uiError(e));
    }
  }
}