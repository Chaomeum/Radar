import { ChangeDetectionStrategy, Component, effect, inject, input, output, signal, untracked } from '@angular/core';
import { RadarApi, type UiError, uiError } from '../../core/api/radar-api';
import { AuthService } from '../../core/auth/auth.service';
import { FechaPipe } from '../../core/format/radar-date';
import { TenantService } from '../../core/tenant/tenant.service';
import { ConfirmService } from '../../core/ui/confirm.service';
import { ErrorBanner } from '../../core/ui/error-banner';
import type { MonitoringRun, MonitoringSchedule, MonitoringSchedulePage } from '../../entities/radar.models';
import { EmptyState, LatestRequest, Pager, RowAction, RowActions, SearchBox, Switch, rangeLabel } from '../../shared/ui';
import { scheduleText } from './monitoring-options';

/** Lista de programaciones de monitoreo del cliente: búsqueda en vivo, estado inline y acciones por fila. */
@Component({
  selector: 'app-monitoring-schedules',
  imports: [FechaPipe, ErrorBanner, EmptyState, Pager, RowAction, RowActions, SearchBox, Switch],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="table-card">
      <h2 id="schedules-title" class="card-title">Programaciones</h2>
      <div class="card-tools">
        <ui-search-box
          label="Buscar programaciones"
          placeholder="Buscar por nombre"
          [value]="query()"
          (valueChange)="onQuery($event)"
        />
      </div>
      @if (error(); as failure) {
        <app-error-banner [error]="failure" [retryable]="true" (retry)="load(page()?.page?.number ?? 0)" />
      }
      @if (loading() && !page()) {
        <ui-empty-state [live]="true">Cargando…</ui-empty-state>
      } @else if (!page()?.content?.length) {
        <ui-empty-state>
          @if (query()) {
            Ninguna programación coincide con la búsqueda.
          } @else {
            Aún no hay programaciones. Crea una con «Nueva programación».
          }
        </ui-empty-state>
      } @else {
        <div class="scroll">
          <table aria-labelledby="schedules-title">
            <thead>
              <tr>
                <th scope="col">Nombre</th>
                <th scope="col">Alcance</th>
                <th scope="col">Frecuencia</th>
                <th scope="col">Próxima revisión</th>
                <th scope="col">Última revisión</th>
                <th scope="col">Estado</th>
                <th scope="col" class="actions">Acciones</th>
              </tr>
            </thead>
            <tbody>
              @for (s of page()!.content; track s.id) {
                <tr>
                  <th scope="row">{{ s.name }}</th>
                  <td class="wrap">
                    {{ s.scopeLabel }}
                    @if (s.suppliersInScope !== null) {
                      <span class="muted"> · {{ s.suppliersInScope }}</span>
                    }
                  </td>
                  <td class="wrap">{{ text(s) }}<br /><span class="muted">Avisa: {{ s.notifyOnlyOnChanges ? 'si hay cambios' : 'siempre' }}</span></td>
                  <td class="soft">{{ s.enabled && s.nextRunAt ? (s.nextRunAt | fecha) : 'Sin programar' }}</td>
                  <td class="soft">{{ s.lastRunAt ? (s.lastRunAt | fecha) : 'Nunca' }}</td>
                  <td class="state">
                    <ui-switch
                      [label]="'Programación ' + s.name + ' activa'"
                      [checked]="isEnabled(s)"
                      [disabled]="readOnly() || toggling().has(s.id)"
                      (checkedChange)="toggle(s, $event)"
                    >
                      {{ isEnabled(s) ? 'Activa' : 'Inactiva' }}
                    </ui-switch>
                  </td>
                  <td class="actions">
                    <ui-row-actions [label]="'Acciones de ' + s.name">
                      <ui-row-action
                        icon="play"
                        label="Revisar ahora"
                        [ariaLabel]="'Revisar ahora ' + s.name"
                        [disabled]="busy()"
                        (run)="runNow(s)"
                      />
                      @if (!readOnly()) {
                        <ui-row-action
                          icon="edit"
                          label="Editar"
                          [ariaLabel]="'Editar ' + s.name"
                          (run)="edit.emit(s)"
                        />
                        <ui-row-action
                          icon="delete"
                          label="Eliminar"
                          danger
                          [ariaLabel]="'Eliminar ' + s.name"
                          [disabled]="busy()"
                          (run)="remove(s)"
                        />
                      }
                    </ui-row-actions>
                  </td>
                </tr>
              }
            </tbody>
          </table>
        </div>
        <ui-pager
          [label]="range()"
          [page]="page()!.page.number"
          [pages]="page()!.page.totalPages"
          [size]="size()"
          (sizeChange)="onSize($event)"
          (step)="load((page()?.page?.number ?? 0) + $event)"
        />
      }
    </div>
  `,
  styles: `
    :host {
      display: block;
      margin-bottom: var(--space-5);
    }
    .table-card {
      display: grid;
      gap: var(--space-3);
    }
    .state,
    .actions {
      white-space: nowrap;
    }
    .soft {
      white-space: normal;
    }
    .wrap {
      min-width: 9rem;
      white-space: normal;
    }
  `,
})
export class MonitoringSchedules {
  private readonly api = inject(RadarApi);
  private readonly tenant = inject(TenantService);
  private readonly confirm = inject(ConfirmService);
  private readonly latest = new LatestRequest();

  /** Cambia cuando hay que volver a leer la lista (p. ej. tras crear o editar en el diálogo). */
  readonly version = input(0);
  readonly edit = output<MonitoringSchedule>();
  /** Se lanzó una revisión de una programación. */
  readonly ran = output<MonitoringRun>();
  /** El estado de alguna programación cambió o se eliminó: el historial y los avisos deben refrescarse. */
  readonly changed = output<string>();

  protected readonly readOnly = inject(AuthService).isClient;
  protected readonly query = signal('');
  protected readonly size = signal(10);
  protected readonly page = signal<MonitoringSchedulePage | null>(null);
  protected readonly loading = signal(false);
  protected readonly busy = signal(false);
  protected readonly error = signal<UiError | null>(null);
  protected readonly optimistic = signal<Record<string, boolean>>({});
  protected readonly toggling = signal<ReadonlySet<string>>(new Set());
  protected readonly text = scheduleText;

  constructor() {
    effect(() => {
      this.tenant.current();
      this.version();
      untracked(() => void this.load(0));
    });
  }

  protected range(): string {
    const p = this.page()?.page;
    return rangeLabel(p ? p.number * p.size : 0, p?.size ?? 0, p?.totalElements ?? 0, 'programaciones');
  }

  protected isEnabled(s: MonitoringSchedule): boolean {
    return this.optimistic()[s.id] ?? s.enabled;
  }
  protected async load(number: number): Promise<void> {
    this.loading.set(true);
    try {
      const data = await this.latest.run((signal) =>
        this.api.monitoringSchedules(Math.max(0, number), this.size(), this.query().trim(), signal),
      );
      if (data) {
        this.page.set(data);
        this.error.set(null);
      }
    } catch (e) {
      this.error.set(uiError(e));
    } finally {
      this.loading.set(false);
    }
  }

  protected onQuery(value: string): void {
    if (value !== this.query()) {
      this.query.set(value);
      void this.load(0);
    }
  }

  protected onSize(size: number): void {
    this.size.set(size);
    void this.load(0);
  }

  /** Aplica el cambio de inmediato (estado optimista); si falla, vuelve al valor anterior y muestra el error. */
  protected async toggle(s: MonitoringSchedule, enabled: boolean): Promise<void> {
    if (enabled === this.isEnabled(s) || this.toggling().has(s.id)) {
      return;
    }
    this.optimistic.update((o) => ({ ...o, [s.id]: enabled }));
    this.toggling.update((ids) => new Set(ids).add(s.id));
    this.error.set(null);
    try {
      await this.api.updateMonitoringSchedule(s.id, {
        name: s.name,
        enabled,
        frequency: s.frequency,
        timeOfDay: s.timeOfDay,
        timeZone: s.timeZone,
        dayOfWeek: s.dayOfWeek,
        dayOfMonth: s.dayOfMonth,
        notifyOnlyOnChanges: s.notifyOnlyOnChanges,
        notifyEmails: s.notifyEmails,
        notifyClientUsers: s.notifyClientUsers,
        scope: s.scope,
      });
      this.changed.emit(`Programación «${s.name}» ${enabled ? 'activada' : 'desactivada'}.`);
      await this.load(this.page()?.page.number ?? 0);
    } catch (e) {
      this.error.set(uiError(e));
    } finally {
      this.optimistic.update(({ [s.id]: _, ...rest }) => rest);
      this.toggling.update((ids) => {
        const next = new Set(ids);
        next.delete(s.id);
        return next;
      });
    }
  }
  protected async remove(s: MonitoringSchedule): Promise<void> {
    const confirmed = await this.confirm.ask({
      title: `Eliminar ${s.name}`,
      message: `Se elimina la programación «${s.name}» y sus proveedores dejan de revisarse con ella. Esta acción no se puede deshacer.`,
      confirmLabel: 'Eliminar programación',
    });
    if (!confirmed) {
      return;
    }
    await this.act(async () => {
      await this.api.deleteMonitoringSchedule(s.id);
      this.changed.emit(`Eliminamos la programación «${s.name}».`);
    });
  }

  protected async runNow(s: MonitoringSchedule): Promise<void> {
    await this.act(async () => {
      this.ran.emit(await this.api.runMonitoringSchedule(s.id));
    });
  }

  private async act(action: () => Promise<void>): Promise<void> {
    this.busy.set(true);
    this.error.set(null);
    try {
      await action();
      await this.load(this.page()?.page.number ?? 0);
    } catch (e) {
      this.error.set(uiError(e));
    } finally {
      this.busy.set(false);
    }
  }
}
