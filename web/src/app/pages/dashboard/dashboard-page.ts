import { Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { RouterLink } from '@angular/router';
import { RadarApi, type UiError, uiError } from '../../core/api/radar-api';
import { FechaPipe } from '../../core/format/radar-date';
import { TenantService } from '../../core/tenant/tenant.service';
import { ErrorBanner } from '../../core/ui/error-banner';
import { RISK_LEVEL, label, tone } from '../../entities/labels';
import type { Dashboard } from '../../entities/radar.models';
import {
  CountryNamePipe,
  EmptyState,
  PageHeader,
  Pager,
  PagingState,
} from '../../shared/ui';

/** Inicio del cliente: sus proveedores, la última revisión del monitoreo, avisos sin leer y hallazgos recientes. */
@Component({
  selector: 'app-dashboard-page',
  imports: [
    RouterLink,
    FechaPipe,
    ErrorBanner,
    PageHeader,
    EmptyState,
    CountryNamePipe,
    Pager,
  ],
  template: `
    <ui-page-header heading="Inicio">
      <p>Resumen de {{ tenant.currentName() }}: tus proveedores, revisiones y avisos.</p>
    </ui-page-header>

    @if (error(); as failure) {
      <app-error-banner [error]="failure" [retryable]="true" (retry)="load()" />
    }
    @if (data(); as d) {
      <div class="stats">
        <a class="stat" routerLink="/terceros">
          <span class="stat-value">{{ d.suppliersActive }}</span>
          <span class="stat-label">Terceros activos</span>
          <small>{{ d.suppliersNotScreened }} sin revisar</small>
        </a>
        <a class="stat" routerLink="/terceros">
          <span class="stat-value">{{ d.suppliersHighRisk + d.suppliersMediumRisk }}</span>
          <span class="stat-label">Con riesgo medio o alto</span>
          <small
            >{{ d.suppliersLowRisk }} con riesgo bajo · {{ d.suppliersClean }} sin hallazgos</small
          >
        </a>
        <a class="stat" routerLink="/monitoreo">
          <span class="stat-value">{{ d.monitoringEnabled ? 'Activo' : 'Apagado' }}</span>
          <span class="stat-label">Monitoreo</span>
          <small>
            Próxima revisión: {{ d.nextRunAt ? (d.nextRunAt | fecha) : 'sin programar' }}
          </small>
        </a>
        <a class="stat" routerLink="/notificaciones">
          <span class="stat-value">{{ d.unreadNotifications }}</span>
          <span class="stat-label">Avisos sin leer</span>
          <small>Ver notificaciones</small>
        </a>
      </div>

      <section class="form-section" aria-labelledby="last-run-title">
        <h2 id="last-run-title">Última revisión</h2>
        @if (d.lastRun; as run) {
          <p class="lead">
            {{ run.startedAt | fecha }} · {{ run.suppliersTotal }} proveedores revisados ·
            <strong>{{ run.suppliersNewFindings }}</strong> con hallazgos nuevos ·
            {{ run.suppliersChanged }} con cambios · {{ run.suppliersFailed }} fallidos
          </p>
        } @else {
          <p class="lead">Aún no hay revisiones. Puedes lanzar una desde Monitoreo.</p>
        }
      </section>

      <div class="table-card">
        <h2 id="findings-title" class="card-title">Hallazgos recientes</h2>
        @if (!d.recentFindings.length) {
          <ui-empty-state>Sin hallazgos recientes.</ui-empty-state>
        } @else {
          <div class="scroll">
            <table aria-labelledby="findings-title">
              <thead>
                <tr>
                  <th scope="col">Proveedor</th>
                  <th scope="col">País</th>
                  <th scope="col">Riesgo</th>
                  <th scope="col">Revisado</th>
                </tr>
              </thead>
              <tbody>
                @for (f of findingsPage().rows; track f.screeningId) {
                  <tr>
                    <td class="name">
                      <a [routerLink]="['/busquedas', f.screeningId]">{{ f.name }}</a>
                    </td>
                    <td>{{ f.country | countryName }}</td>
                    <td>
                      <span class="badge" [class]="tone(f.riskLevel)">{{
                        label(f.riskLevel)
                      }}</span>
                    </td>
                    <td>{{ f.screenedAt | fecha }}</td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
          <ui-pager
            [label]="findingsPage().label"
            [page]="findingsPage().page"
            [pages]="findingsPage().pages"
            [size]="findingsPage().size"
            (sizeChange)="paging.setSize('findings', $event)"
            (step)="paging.step('findings', $event, findingsPage())"
          />
        }
      </div>
    } @else if (!error()) {
      <ui-empty-state [live]="true">Cargando…</ui-empty-state>
    }
  `,
})
export class DashboardPage {
  private readonly api = inject(RadarApi);
  protected readonly tenant = inject(TenantService);
  protected readonly data = signal<Dashboard | null>(null);
  protected readonly error = signal<UiError | null>(null);
  protected readonly paging = new PagingState();
  protected readonly findingsPage = computed(() =>
    this.paging.view('findings', this.data()?.recentFindings ?? [], 'hallazgos'),
  );

  protected label = (level: string) => label(RISK_LEVEL, level);
  protected tone = (level: string) => tone(RISK_LEVEL, level);

  constructor() {
    effect(() => {
      this.tenant.current();
      untracked(() => void this.load());
    });
  }

  protected async load(): Promise<void> {
    this.error.set(null);
    try {
      this.data.set(await this.api.dashboard());
    } catch (e) {
      this.error.set(uiError(e));
    }
  }
}
