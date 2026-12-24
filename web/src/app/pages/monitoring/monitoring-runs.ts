import { ChangeDetectionStrategy, Component, input, output } from '@angular/core';
import { FechaPipe } from '../../core/format/radar-date';
import type { MonitoringRun, MonitoringRunPage } from '../../entities/radar.models';
import { EmptyState, Pager } from '../../shared/ui';
import { RUN_STATUS } from './monitoring-options';

/** Registro de revisiones de monitoreo (manuales y programadas) con el resultado y el correo de cada una. */
@Component({
  selector: 'app-monitoring-runs',
  imports: [FechaPipe, EmptyState, Pager],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="table-card">
      <h2 id="runs-title" class="card-title">Historial de revisiones</h2>
      <div class="card-filters">
        <div class="field">
          <label for="runs-schedule">Programación</label>
          <select id="runs-schedule" [value]="scheduleId()" (change)="scheduleChange.emit($any($event.target).value)">
            <option value="" [selected]="!scheduleId()">Todas</option>
            @for (s of schedules(); track s.id) {
              <option [value]="s.id" [selected]="s.id === scheduleId()">{{ s.name }}</option>
            }
          </select>
        </div>
      </div>
      @if (loading()) {
        <ui-empty-state [live]="true">Cargando…</ui-empty-state>
      } @else if (!runs()?.content?.length) {
        <ui-empty-state>
          Aún no hay revisiones. Pulsa «Revisar ahora» o espera a la próxima programada.
        </ui-empty-state>
      } @else {
        <div class="scroll">
          <table aria-labelledby="runs-title">
            <thead>
              <tr>
                <th scope="col">Inicio</th>
                <th scope="col">Duración</th>
                <th scope="col">Programación</th>
                <th scope="col">Origen</th>
                <th scope="col">Estado</th>
                <th scope="col">Proveedores</th>
                <th scope="col">Con hallazgos nuevos</th>
                <th scope="col">Con cambios</th>
                <th scope="col">Sin cambios</th>
                <th scope="col">Fallidos</th>
                <th scope="col">Correo</th>
              </tr>
            </thead>
            <tbody>
              @for (run of runs()!.content; track run.id) {
                <tr>
                  <td>
                    <button
                      type="button"
                      class="cell-link"
                      aria-haspopup="dialog"
                      [attr.aria-label]="'Ver proveedores de la revisión del ' + (run.startedAt | fecha)"
                      (click)="open.emit(run)"
                    >
                      {{ run.startedAt | fecha }}
                    </button>
                  </td>
                  <td class="muted">{{ duration(run) }}</td>
                  <td>{{ run.scheduleName ?? 'Manual' }}</td>
                  <td>{{ run.trigger === 'Manual' ? 'Manual' : 'Programada' }}</td>
                  <td>
                    <span class="badge" [class]="tone(run)">{{ statusLabel(run) }}</span>
                  </td>
                  <td>{{ run.suppliersTotal }}</td>
                  <td>{{ run.suppliersNewFindings }}</td>
                  <td>{{ run.suppliersChanged }}</td>
                  <td>{{ run.suppliersUnchanged }}</td>
                  <td>{{ run.suppliersFailed }}</td>
                  <td>
                    @if (run.emailsTotal > 0) {
                      <span class="badge" [class]="run.emailsFailed > 0 ? 'danger' : run.emailsPending > 0 ? 'warning' : 'success'">
                        {{ emailText(run) }}
                      </span>
                    } @else {
                      <span class="muted">Sin correo</span>
                    }
                  </td>
                </tr>
              }
            </tbody>
          </table>
        </div>
        <ui-pager
          [label]="range()"
          [page]="runs()!.page.number"
          [pages]="runs()!.page.totalPages"
          [size]="size()"
          (sizeChange)="sizeChange.emit($event)"
          (step)="step.emit($event)"
        />
      }
    </div>
  `,
  styles: `
    .card-filters {
      padding: var(--space-3) var(--space-5) var(--space-4);
    }
    .card-filters .field {
      max-width: 320px;
    }
  `,
})
export class MonitoringRuns {
  readonly runs = input<MonitoringRunPage | null>(null);
  readonly loading = input(false);
  /** Programaciones para el filtro; scheduleId es la elegida (vacío: todas). */
  readonly schedules = input<readonly { id: string; name: string }[]>([]);
  readonly scheduleId = input('');
  readonly scheduleChange = output<string>();
  readonly size = input(10);
  readonly range = input('');
  readonly open = output<MonitoringRun>();
  readonly sizeChange = output<number>();
  readonly step = output<-1 | 1>();

  protected statusLabel(run: MonitoringRun): string {
    return RUN_STATUS[run.status].label;
  }

  protected tone(run: MonitoringRun): string {
    return RUN_STATUS[run.status].tone;
  }

  protected duration(run: MonitoringRun): string {
    if (!run.completedAt) {
      return '—';
    }
    const seconds = Math.max(
      0,
      Math.round((Date.parse(run.completedAt) - Date.parse(run.startedAt)) / 1000),
    );
    return seconds < 60 ? `${seconds} s` : `${Math.floor(seconds / 60)} min ${seconds % 60} s`;
  }

  protected emailText(run: MonitoringRun): string {
    if (run.emailsFailed > 0) {
      return `${run.emailsFailed} fallido${run.emailsFailed === 1 ? '' : 's'} de ${run.emailsTotal}`;
    }
    if (run.emailsPending > 0) {
      return `${run.emailsPending} pendiente${run.emailsPending === 1 ? '' : 's'}`;
    }
    return `${run.emailsSent} enviado${run.emailsSent === 1 ? '' : 's'}`;
  }
}
