import { FechaPipe } from '../../core/format/radar-date';
import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { RadarApi, type UiError, uiError } from '../../core/api/radar-api';
import { ErrorBanner } from '../../core/ui/error-banner';
import {
  EmptyState,
  FilterBar,
  FilterDrawer,
  FilterField,
  Icon,
  LatestRequest,
  PageHeader,
  Pager,
  Toolbar,
  activeFilters,
  rangeLabel,
} from '../../shared/ui';
import { ExecutionReference } from './execution-reference';
import { ExecutionCalls } from './execution-calls';
import { TenantService } from '../../core/tenant/tenant.service';
import { SCREENING_STATUS, formatDuration, label, tone } from '../../entities/labels';
import { countryName } from '../../entities/countries';
import type {
  ApplicationAdmin,
  Execution,
  ExecutionPage,
  ScreeningStatus,
  TenantAdmin,
} from '../../entities/radar.models';

@Component({
  selector: 'app-executions-page',
  imports: [
    FechaPipe,
    ErrorBanner,
    PageHeader,
    EmptyState,
    Pager,
    FilterBar,
    FilterDrawer,
    FilterField,
    Icon,
    Toolbar,
    ExecutionCalls,
    ExecutionReference,
  ],
  template: `
    <ui-page-header heading="Historial de ejecuciones">
      <p>Todas las búsquedas recibidas, con la aplicación y el cliente de donde llegaron.</p>
      <ui-toolbar actions>
        <button type="button" class="btn" [disabled]="loading()" (click)="refresh()">
          <ui-icon name="refresh" /> Actualizar
        </button>
      </ui-toolbar>
    </ui-page-header>

    @if (error(); as failure) {
      <app-error-banner [error]="failure" [retryable]="true" (retry)="refresh()" />
    }

    <ui-filter-bar>
      <ui-filter-drawer [count]="activeCount()" (cleared)="clear()">
        <ui-filter-field label="Aplicación" controlId="x-application">
          <select
            id="x-application"
            [value]="application()"
            (change)="onFilter('application', $event)"
          >
            <option value="">Todas las aplicaciones</option>
            @for (a of applications(); track a.code) {
              <option [value]="a.code">{{ a.name }}</option>
            }
          </select>
        </ui-filter-field>
        <ui-filter-field label="Cliente" controlId="x-tenant">
          <select id="x-tenant" [value]="tenantCode()" (change)="onFilter('tenant', $event)">
            <option value="">Todos los clientes</option>
            @for (t of tenants(); track t.code) {
              <option [value]="t.code">{{ t.name }}</option>
            }
          </select>
        </ui-filter-field>
        <ui-filter-field label="Estado" controlId="x-status">
          <select id="x-status" [value]="status()" (change)="onFilter('status', $event)">
            <option value="">Todos los estados</option>
            @for (s of statuses; track s) {
              <option [value]="s">{{ statusLabel(s) }}</option>
            }
          </select>
        </ui-filter-field>
      </ui-filter-drawer>
    </ui-filter-bar>
    <div class="table-card">
      @if (loading()) {
        <ui-empty-state [live]="true">Cargando…</ui-empty-state>
      } @else if (!data()?.content?.length) {
        <ui-empty-state>No hay ejecuciones con esos filtros.</ui-empty-state>
      } @else {
        <div class="scroll">
          <table aria-label="Historial de ejecuciones">
            <thead>
              <tr>
                <th scope="col">Aplicación</th>
                <th scope="col">Cliente</th>
                <th scope="col">Sujeto</th>
                <th scope="col">Referencia de origen</th>
                <th scope="col">Estado</th>
                <th scope="col">Fuentes</th>
                <th scope="col">Solicitada</th>
                <th scope="col">Duración</th>
              </tr>
            </thead>
            <tbody>
              @for (row of data()!.content; track row.id) {
                <tr>
                  <td>
                    <strong>{{ row.applicationName }}</strong>
                    <div class="muted">{{ row.applicationCode }}</div>
                  </td>
                  <td>
                    <strong>{{ row.tenantName }}</strong>
                    <div class="muted">{{ row.tenantCode }}</div>
                  </td>
                  <td class="name">
                    <button
                      type="button"
                      class="cell-link"
                      [attr.aria-label]="'Ver resultados de ' + (row.subjectName || row.id)"
                      (click)="open(row)"
                    >
                      <strong>{{ row.subjectName || '—' }}</strong>
                    </button>
                    <div class="muted">
                      {{ row.subjectType === 'Company' ? 'Persona jurídica' : 'Persona natural' }}
                      @if (row.country) {
                        · {{ countryName(row.country) }}
                      }
                    </div>
                  </td>
                  <td>
                    <app-execution-reference
                      [reference]="row.externalReference"
                      [application]="row.applicationName"
                    />
                  </td>
                  <td>
                    <span class="badge" [class]="badgeTone(row.status)">{{
                      statusLabel(row.status)
                    }}</span>
                  </td>
                  <td>
                    {{ row.completed }} de {{ row.sources }}
                    @if (row.failed) {
                      <div class="muted">{{ row.failed }} con error</div>
                    }
                    @if (row.skipped) {
                      <div class="muted">{{ row.skipped }} omitidas</div>
                    }
                    <button
                      type="button"
                      class="btn small"
                      [attr.aria-expanded]="calls() === row.id"
                      [attr.aria-controls]="'calls-' + row.id"
                      (click)="toggleCalls(row.id)"
                    >
                      {{ calls() === row.id ? 'Ocultar llamadas' : 'Ver llamadas' }}
                    </button>
                  </td>
                  <td class="muted">{{ row.requestedAt | fecha }}</td>
                  <td class="muted">{{ duration(row) }}</td>
                </tr>
                @if (calls() === row.id) {
                  <tr [id]="'calls-' + row.id">
                    <td colspan="8"><app-execution-calls [executionId]="row.id" /></td>
                  </tr>
                }
              }
            </tbody>
          </table>
        </div>
        <ui-pager
          [label]="rangeLabel()"
          [page]="data()!.page.number"
          [pages]="data()!.page.totalPages"
          [size]="size()"
          (sizeChange)="onSize($event)"
          (step)="go($event)"
        />
      }
    </div>
  `,
})
export class ExecutionsPage implements OnInit {
  protected readonly countryName = countryName;
  private readonly api = inject(RadarApi);
  private readonly router = inject(Router);
  private readonly context = inject(TenantService);

  protected readonly statuses = Object.keys(SCREENING_STATUS) as ScreeningStatus[];
  protected readonly size = signal(10);
  /** Ejecución con el registro de llamadas desplegado; se consulta al abrirlo. */
  protected readonly calls = signal<string | null>(null);
  protected readonly application = signal('');
  protected readonly tenantCode = signal('');
  protected readonly status = signal<ScreeningStatus | ''>('');
  protected readonly activeCount = computed(() =>
    activeFilters([this.application(), this.tenantCode(), this.status()]),
  );
  private readonly latest = new LatestRequest();
  protected readonly applications = signal<ApplicationAdmin[]>([]);
  protected readonly tenants = signal<TenantAdmin[]>([]);
  protected readonly data = signal<ExecutionPage | null>(null);
  protected readonly loading = signal(true);
  protected readonly error = signal<UiError | null>(null);

  ngOnInit(): void {
    void this.loadFilters();
    void this.load(0);
  }

  protected toggleCalls(id: string): void {
    this.calls.update((current) => (current === id ? null : id));
  }

  protected statusLabel(s: string): string {
    return label(SCREENING_STATUS, s);
  }

  protected badgeTone(s: string): string {
    return tone(SCREENING_STATUS, s);
  }

  protected duration(row: Execution): string {
    return formatDuration(row.requestedAt, row.completedAt);
  }

  protected onFilter(kind: 'application' | 'tenant' | 'status', event: Event): void {
    const value = (event.target as HTMLSelectElement).value;
    if (kind === 'application') {
      this.application.set(value);
    } else if (kind === 'tenant') {
      this.tenantCode.set(value);
    } else {
      this.status.set(value as ScreeningStatus | '');
    }
    void this.load(0);
  }

  protected clear(): void {
    this.application.set('');
    this.tenantCode.set('');
    this.status.set('');
    void this.load(0);
  }

  protected onSize(size: number): void {
    this.size.set(size);
    void this.load(0);
  }

  protected rangeLabel(): string {
    const page = this.data()?.page;
    return rangeLabel(
      page ? page.number * page.size : 0,
      page?.size ?? 0,
      page?.totalElements ?? 0,
      'ejecuciones',
    );
  }
  protected refresh(): void {
    this.calls.set(null);
    void this.load(this.data()?.page.number ?? 0);
  }

  protected go(delta: -1 | 1): void {
    void this.load((this.data()?.page.number ?? 0) + delta);
  }

  /** El detalle se consulta con el contexto del cliente, así que se cambia antes de abrirlo. */
  protected open(row: Execution): void {
    this.context.selectProject(row.applicationCode);
    this.context.select(row.tenantCode);
    void this.router.navigate(['/busquedas', row.id]);
  }

  private async loadFilters(): Promise<void> {
    try {
      const [applications, tenants] = await Promise.all([
        this.api.adminApplications(),
        this.api.adminTenants(),
      ]);
      this.applications.set(applications);
      this.tenants.set(tenants);
    } catch (e) {
      this.error.set(uiError(e));
    }
  }

  private async load(page: number): Promise<void> {
    this.loading.set(true);
    this.error.set(null);
    try {
      const result = await this.latest.run((signal) =>
        this.api.adminExecutions(
          page,
          this.size(),
          { application: this.application(), tenant: this.tenantCode(), status: this.status() },
          signal,
        ),
      );
      if (result) {
        this.data.set(result);
        this.loading.set(false);
      }
    } catch (e) {
      this.error.set(uiError(e));
      this.loading.set(false);
    }
  }
}
