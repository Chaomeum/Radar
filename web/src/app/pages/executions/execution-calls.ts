import { ChangeDetectionStrategy, Component, OnInit, inject, input, signal } from '@angular/core';
import { RadarApi, type UiError, uiError } from '../../core/api/radar-api';
import { ErrorBanner } from '../../core/ui/error-banner';
import { EmptyState } from '../../shared/ui/empty-state';
import { FAULT_TEXT } from '../../core/api/search-text';
import type { SourceCall } from '../../entities/radar.models';

/** Registro de llamadas de una ejecución: cada intento de cada fuente contra su servicio externo. */
@Component({
  selector: 'app-execution-calls',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [ErrorBanner, EmptyState],
  template: `
    @if (error(); as failure) {
      <app-error-banner [error]="failure" [retryable]="true" (retry)="load()" />
    } @else if (loading()) {
      <ui-empty-state [live]="true">Cargando llamadas…</ui-empty-state>
    } @else if (!calls().length) {
      <ui-empty-state>
        No hay llamadas registradas: el registro está apagado o ya se purgó.
      </ui-empty-state>
    } @else {
      <ul class="calls" aria-label="Llamadas a los servicios externos">
        @for (call of calls(); track call.sourceCode + call.attempt) {
          <li>
            <span class="badge" [class]="call.outcome === 'Succeeded' ? 'success' : 'danger'">{{
              call.outcome === 'Succeeded' ? 'Correcta' : 'Fallida'
            }}</span>
            @if (faultOf(call); as fault) {
              <span class="badge warning" [title]="fault.hint">{{ fault.label }}</span>
            }
            <strong>{{ call.sourceCode }}</strong>
            <span class="muted">
              intento {{ call.attempt }} · {{ call.host || 'host desconocido' }}
              @if (call.httpStatus) {
                · HTTP {{ call.httpStatus }}
              }
              · {{ call.durationMs }} ms
              @if (call.phase) {
                · fase {{ call.phase }}
              }
              @if (call.exceptionType) {
                · {{ call.exceptionType }}
              }
              @if (call.errorCode) {
                · {{ call.errorCode }}{{ call.retryable ? ' (reintentable)' : '' }}
              }
              @if (call.retryAfterSeconds) {
                · Retry-After {{ call.retryAfterSeconds }} s
              }
              @if (call.backoffMs) {
                · espera {{ call.backoffMs }} ms
              }
            </span>
            @if (call.detail) {
              <div class="muted detail">{{ call.detail }}</div>
            }
          </li>
        }
      </ul>
    }
  `,
  styles: `
    .calls {
      list-style: none;
      margin: 0;
      padding: 0;
      display: grid;
      gap: 8px;
    }
    li {
      display: flex;
      flex-wrap: wrap;
      align-items: baseline;
      gap: 4px 8px;
      overflow-wrap: anywhere;
    }
    .detail {
      flex-basis: 100%;
    }
  `,
})
export class ExecutionCalls implements OnInit {
  private readonly api = inject(RadarApi);

  readonly executionId = input.required<string>();

  protected readonly calls = signal<SourceCall[]>([]);
  protected readonly loading = signal(true);
  protected readonly error = signal<UiError | null>(null);

  protected faultOf(call: SourceCall): { label: string; hint: string } | null {
    return call.faultKind ? (FAULT_TEXT[call.faultKind] ?? FAULT_TEXT['Unknown']) : null;
  }

  ngOnInit(): void {
    void this.load();
  }

  protected async load(): Promise<void> {
    this.loading.set(true);
    this.error.set(null);
    try {
      this.calls.set(await this.api.adminExecutionCalls(this.executionId()));
    } catch (e) {
      this.error.set(uiError(e));
    } finally {
      this.loading.set(false);
    }
  }
}
