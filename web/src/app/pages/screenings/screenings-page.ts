import { FechaPipe } from '../../core/format/radar-date';
import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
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
  ReportDownloads,
  RowAction,
  RowActions,
  SearchBox,
  Toolbar,
  activeFilters,
  rangeLabel,
} from '../../shared/ui';
import type {
  ScreeningFilters,
  ScreeningOrigin,
  ScreeningPage,
  ScreeningStatus,
  SubjectType,
} from '../../entities/radar.models';
import {
  SCREENING_STATUS,
  SUBJECT_TYPE,
  formatDuration,
  label,
  tone,
} from '../../entities/labels';

/** Primer instante del día `YYYY-MM-DD` en la hora local, en ISO; `plusDays` mueve el día. */
interface ScreeningForm {
  name: string;
  type: SubjectType | '';
  status: ScreeningStatus | '';
  by: string;
  origin: ScreeningOrigin | '';
  from: string;
  to: string;
}

const EMPTY_FORM: ScreeningForm = {
  name: '',
  type: '',
  status: '',
  by: '',
  origin: '',
  from: '',
  to: '',
};

const dayStart = (day: string, plusDays = 0): string => {
  const [y, m, d] = day.split('-').map(Number);
  return new Date(y, m - 1, d + plusDays).toISOString();
};

@Component({
  selector: 'app-screenings-page',
  imports: [
    RouterLink,
    FechaPipe,
    ErrorBanner,
    PageHeader,
    EmptyState,
    Pager,
    RowAction,
    RowActions,
    FilterBar,
    FilterDrawer,
    FilterField,
    Icon,
    SearchBox,
    Toolbar,
  ],
  template: `
    <ui-page-header heading="Resultados">
      <p>Histórico de búsquedas realizadas.</p>
      <ui-toolbar actions>
        <a class="btn primary" routerLink="/buscar"><ui-icon name="add" /> Nueva búsqueda</a>
        <button type="button" class="btn" [disabled]="loading()" (click)="refresh()">
          <ui-icon name="refresh" /> Actualizar
        </button>
      </ui-toolbar>
    </ui-page-header>

    @if (error(); as failure) {
      <app-error-banner [error]="failure" [retryable]="true" (retry)="refresh()" />
    }

    <ui-filter-bar>
      <ui-search-box
        label="Buscar por nombre del tercero"
        placeholder="Buscar por nombre del tercero"
        [value]="form().name"
        (valueChange)="patch({ name: $event })"
      />
      <ui-filter-drawer [count]="activeCount()" (cleared)="clear()">
        <ui-filter-field label="Tipo" controlId="f-type">
          <select id="f-type" [value]="form().type" (change)="patch({ type: $any($event.target).value })">
            <option value="">Todos</option>
            <option value="Person">{{ typeLabels.Person }}</option>
            <option value="Company">{{ typeLabels.Company }}</option>
          </select>
        </ui-filter-field>
        <ui-filter-field label="Estado" controlId="f-status">
          <select
            id="f-status"
            [value]="form().status"
            (change)="patch({ status: $any($event.target).value })"
          >
            <option value="">Todos los estados</option>
            @for (s of statuses; track s) {
              <option [value]="s">{{ statusLabel(s) }}</option>
            }
          </select>
        </ui-filter-field>
        <ui-filter-field label="Ejecutada por" controlId="f-by">
          <ui-search-box
            inputId="f-by"
            label="Ejecutada por"
            placeholder="Correo o nombre"
            [value]="form().by"
            (valueChange)="patch({ by: $event })"
          />
        </ui-filter-field>
        <ui-filter-field label="Ejecución" controlId="f-origin">
          <select
            id="f-origin"
            [value]="form().origin"
            (change)="patch({ origin: $any($event.target).value })"
          >
            <option value="">Manual y automática</option>
            <option value="Manual">Manual</option>
            <option value="Automatic">Automática</option>
          </select>
        </ui-filter-field>
        <ui-filter-field label="Solicitada desde" controlId="f-from">
          <input
            id="f-from"
            type="date"
            [value]="form().from"
            (change)="patch({ from: $any($event.target).value })"
          />
        </ui-filter-field>
        <ui-filter-field label="Solicitada hasta" controlId="f-to">
          <input
            id="f-to"
            type="date"
            [value]="form().to"
            (change)="patch({ to: $any($event.target).value })"
          />
        </ui-filter-field>
      </ui-filter-drawer>
    </ui-filter-bar>
    @if (reports.failed(); as failure) {
      <app-error-banner [error]="failure" />
    }
    <div class="table-card">
      @if (loading()) {
        <ui-empty-state [live]="true">Cargando…</ui-empty-state>
      } @else if (!data()?.content?.length) {
        <ui-empty-state>{{
          filtered() ? 'Ninguna búsqueda coincide con los filtros.' : 'Aún no hay búsquedas.'
        }}</ui-empty-state>
      } @else {
        <div class="scroll">
          <table aria-label="Histórico de búsquedas realizadas">
            <thead>
              <tr>
                <th scope="col">Nombre del tercero</th>
                <th scope="col">Tipo</th>
                <th scope="col">Ejecutada por</th>
                <th scope="col">Estado</th>
                <th scope="col">Solicitada</th>
                <th scope="col">Completada</th>
                <th scope="col">Duración</th>
                <th scope="col" class="actions">Acciones</th>
              </tr>
            </thead>
            <tbody>
              @for (row of data()!.content; track row.id) {
                <tr>
                  <td class="name">
                    <a [routerLink]="['/busquedas', row.id]"
                      ><strong>{{ row.subjectName }}</strong></a
                    >
                  </td>
                  <td>
                    <span class="badge" [class.info]="row.subjectType === 'Company'">{{
                      typeLabel(row.subjectType)
                    }}</span>
                  </td>
                  <td class="muted">
                    {{ row.requestedBy || '—' }}
                    @if (row.origin === 'Automatic') {
                      <span class="badge">Automática</span>
                    }
                  </td>
                  <td>
                    <span class="badge" [class]="badgeTone(row.status)">{{
                      statusLabel(row.status)
                    }}</span>
                  </td>
                  <td class="muted">{{ row.requestedAt | fecha }}</td>
                  <td class="muted">
                    {{ row.completedAt ? (row.completedAt | fecha) : '—' }}
                  </td>
                  <td class="muted">{{ duration(row) }}</td>
                  <td class="actions">
                    <ui-row-actions [label]="'Acciones de ' + row.subjectName">
                      <ui-row-action
                        icon="download"
                        label="Descargar reporte PDF"
                        hint="El reporte estará disponible al terminar la búsqueda"
                        [ariaLabel]="'Descargar reporte PDF de ' + row.subjectName"
                        [disabled]="!reportReady(row.status) || reports.busy() !== null"
                        (run)="reports.download(row.id)"
                      />
                    </ui-row-actions>
                  </td>
                </tr>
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
export class ScreeningsPage implements OnInit {
  private readonly api = inject(RadarApi);
  protected readonly reports = new ReportDownloads(this.api);

  protected readonly statuses = Object.keys(SCREENING_STATUS) as ScreeningStatus[];
  protected readonly typeLabels = SUBJECT_TYPE;
  protected readonly size = signal(10);
  protected readonly form = signal<ScreeningForm>({ ...EMPTY_FORM });
  /** El globo de «Filtros» cuenta solo los del panel; el nombre ya se ve en el cuadro de búsqueda. */
  protected readonly activeCount = computed(() => {
    const { name: _name, ...drawer } = this.form();
    return activeFilters(Object.values(drawer));
  });
  protected readonly filtered = computed(() => activeFilters(Object.values(this.form())) > 0);
  private readonly latest = new LatestRequest();
  private applied: ScreeningFilters = {};  protected readonly data = signal<ScreeningPage | null>(null);
  protected readonly loading = signal(true);
  protected readonly error = signal<UiError | null>(null);

  ngOnInit(): void {
    void this.load(0);
  }

  protected duration(row: { requestedAt: string; completedAt: string | null }): string {
    return formatDuration(row.requestedAt, row.completedAt);
  }

  protected reportReady(status: ScreeningStatus): boolean {
    return status === 'Completed' || status === 'CompletedWithErrors';
  }

  protected statusLabel(s: string): string {
    return label(SCREENING_STATUS, s);
  }

  protected typeLabel(t: string): string {
    return (SUBJECT_TYPE as Record<string, string>)[t] ?? t;
  }

  protected badgeTone(s: string): string {
    return tone(SCREENING_STATUS, s);
  }

  /** Cada cambio de filtro se aplica al momento, vuelve a la primera página y cancela la consulta anterior. */
  protected patch(change: Partial<ScreeningForm>): void {
    this.form.update((f) => ({ ...f, ...change }));
    const f = this.form();
    this.applied = {
      status: f.status,
      subjectName: f.name,
      subjectType: f.type,
      requestedBy: f.by,
      origin: f.origin,
      ...(f.from ? { requestedFrom: dayStart(f.from) } : {}),
      ...(f.to ? { requestedTo: dayStart(f.to, 1) } : {}),
    };
    void this.load(0);
  }

  protected clear(): void {
    this.patch({ ...EMPTY_FORM });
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
      'resultados',
    );
  }
  protected refresh(): void {
    void this.load(this.data()?.page.number ?? 0);
  }

  protected go(delta: -1 | 1): void {
    void this.load((this.data()?.page.number ?? 0) + delta);
  }

  private async load(page: number): Promise<void> {
    this.loading.set(true);
    this.error.set(null);
    try {
      const result = await this.latest.run((signal) =>
        this.api.screenings(page, this.size(), this.applied, signal),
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
