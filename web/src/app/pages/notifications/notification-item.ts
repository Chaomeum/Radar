import { ChangeDetectionStrategy, Component, computed, input, output } from '@angular/core';
import { RouterLink } from '@angular/router';
import { FechaPipe } from '../../core/format/radar-date';
import { RISK_LEVEL, label, tone } from '../../entities/labels';
import {
  RUN_COMPLETED,
  dataCount,
  notificationOrigin,
  notificationRunQuery,
  notificationTitle,
  plural,
} from '../../entities/notification-summary';
import type { RadarNotification } from '../../entities/radar.models';

/** Tercero con novedades, tal como llega en el aviso `monitoring.run.completed`. */
interface ChangedSupplier {
  supplierId: string;
  name: string;
  previousRiskLevel: string | null;
  riskLevel: string | null;
  newCount: number;
  resolvedCount: number;
  severityIncreasedCount: number;
  screeningId: string | null;
}

const joinNonEmpty = (parts: (string | false)[]): string =>
  parts.filter((p): p is string => !!p).join(' · ');

/** Un aviso del monitoreo en el idioma del cliente: qué terceros cambiaron, con qué riesgo y dónde verlo. */
@Component({
  selector: 'li[app-notification-item]',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, FechaPipe],
  host: { '[class.unread]': '!notification().readAt' },
  template: `
    <div>
      <h2 class="item-title">
        {{ title() }}
        @if (!notification().readAt) {
          <span class="badge info">Nueva</span>
        }
      </h2>
      <p class="meta">
        <time [attr.datetime]="notification().createdAt">{{
          notification().createdAt | fecha
        }}</time>
        @for (m of meta(); track m) {
          · {{ m }}
        }
      </p>
      @if (suppliers().length) {
        <ul class="changes" aria-label="Terceros con novedades">
          @for (s of suppliers(); track s.supplierId) {
            <li class="change">
              @if (s.screeningId) {
                <a class="who" [routerLink]="['/busquedas', s.screeningId]" (click)="read.emit()">{{
                  s.name
                }}</a>
              } @else {
                <span class="who">{{ s.name }}</span>
              }
              @if (s.riskLevel) {
                <span class="risk">
                  @if (s.previousRiskLevel && s.previousRiskLevel !== s.riskLevel) {
                    <span class="badge" [class]="riskTone(s.previousRiskLevel)">{{
                      riskLabel(s.previousRiskLevel)
                    }}</span>
                    <span class="note">pasó a</span>
                  }
                  <span class="badge" [class]="riskTone(s.riskLevel)">{{
                    riskLabel(s.riskLevel)
                  }}</span>
                </span>
              }
              <span class="note detail">{{ changeDetail(s) }}</span>
            </li>
          }
        </ul>
      }
      @if (more() > 0) {
        <p class="summary">
          Hay {{ more() === 1 ? '1 tercero más' : more() + ' terceros más' }} con novedades en la
          revisión.
        </p>
      }
      @if (summary()) {
        <p class="summary">{{ summary() }}</p>
      }
    </div>
    <div class="item-actions">
      @if (runQuery(); as query) {
        <a class="btn" [routerLink]="['/monitoreo']" [queryParams]="query" (click)="read.emit()"
          >Ver revisión</a
        >
      }
      @if (!notification().readAt) {
        <button type="button" class="btn quiet" (click)="read.emit()">Marcar como leída</button>
      }
      @if (notification().archivedAt) {
        <button type="button" class="btn quiet" (click)="archived.emit(false)">
          Devolver a la bandeja
        </button>
      } @else {
        <button type="button" class="btn quiet" (click)="archived.emit(true)">Archivar</button>
      }
    </div>
  `,
  styles: `
    :host {
      display: grid;
      grid-template-columns: minmax(0, 1fr) auto;
      align-items: start;
      gap: var(--space-3) var(--space-5);
      padding: var(--space-4) var(--space-5);
      border-bottom: 1px solid var(--border);
    }
    :host(.unread) {
      background: var(--surface-tint);
    }
    .item-title {
      display: flex;
      flex-wrap: wrap;
      align-items: center;
      gap: var(--space-2);
      font-size: 0.9375rem;
      font-weight: 600;
    }
    :host(.unread) .item-title {
      font-weight: 700;
    }
    .meta,
    .summary,
    .note {
      color: var(--muted);
      font-size: 0.8125rem;
    }
    .meta {
      margin: var(--space-1) 0 0;
    }
    .summary {
      margin: var(--space-2) 0 0;
    }
    .changes {
      display: grid;
      gap: var(--space-2);
      margin: var(--space-3) 0 0;
      padding: 0;
      list-style: none;
    }
    .change,
    .risk {
      display: flex;
      flex-wrap: wrap;
      align-items: center;
      gap: var(--space-1) var(--space-2);
    }
    .who {
      font-weight: 600;
      color: var(--text);
    }
    .detail {
      flex-basis: 100%;
    }
    .item-actions {
      display: flex;
      flex-direction: column;
      align-items: stretch;
      gap: var(--space-2);
    }
    .item-actions .btn {
      justify-content: center;
    }
    .btn.quiet {
      border-color: transparent;
      background: transparent;
      color: var(--muted);
    }
    @media (max-width: 700px) {
      :host {
        grid-template-columns: 1fr;
        padding: var(--space-4);
      }
      .item-actions {
        flex-direction: row;
        flex-wrap: wrap;
      }
    }
  `,
})
export class NotificationItem {
  readonly notification = input.required<RadarNotification>();
  /** El usuario abrió el aviso o pidió marcarlo como leído. */
  readonly read = output<void>();
  /** El usuario pidió archivarlo (`true`) o devolverlo a la bandeja (`false`), para todo el equipo. */
  readonly archived = output<boolean>();

  private readonly isRun = computed(() => this.notification().type === RUN_COMPLETED);
  private readonly changed = computed(
    () => this.count('suppliersNewFindings') + this.count('suppliersChanged'),
  );

  protected readonly suppliers = computed<ChangedSupplier[]>(() => {
    const list = this.notification().data['suppliers'];
    return this.isRun() && Array.isArray(list) ? (list as ChangedSupplier[]) : [];
  });

  protected readonly title = computed(() => notificationTitle(this.notification()));

  protected readonly meta = computed(() => {
    const origin = notificationOrigin(this.notification());
    if (!origin) return [];
    const total = this.count('suppliersTotal');
    return total > 0 ? [origin, plural(total, 'tercero revisado', 'terceros revisados')] : [origin];
  });

  protected readonly more = computed(() =>
    this.isRun() ? Math.max(0, this.changed() - this.suppliers().length) : 0,
  );

  protected readonly summary = computed(() => {
    if (!this.isRun()) return '';
    const unchanged = this.count('suppliersUnchanged');
    const baseline = this.count('suppliersBaseline');
    const failed = this.count('suppliersFailed');
    return joinNonEmpty([
      unchanged > 0 && `${unchanged} sin cambios`,
      baseline > 0 && plural(baseline, 'revisado por primera vez', 'revisados por primera vez'),
      failed > 0 && plural(failed, 'no se pudo revisar', 'no se pudieron revisar'),
    ]);
  });

  /** El aviso de una revisión abre sus cambios en Monitoreo. */
  protected readonly runQuery = computed(() => notificationRunQuery(this.notification()));

  protected riskLabel = (level: string) => label(RISK_LEVEL, level);
  protected riskTone = (level: string) => tone(RISK_LEVEL, level);

  protected changeDetail(s: ChangedSupplier): string {
    return joinNonEmpty([
      s.newCount > 0 && plural(s.newCount, 'hallazgo nuevo', 'hallazgos nuevos'),
      s.severityIncreasedCount > 0 &&
        plural(
          s.severityIncreasedCount,
          'hallazgo subió de riesgo',
          'hallazgos subieron de riesgo',
        ),
      s.resolvedCount > 0 &&
        plural(s.resolvedCount, 'hallazgo ya no aparece', 'hallazgos ya no aparecen'),
    ]);
  }

  private count(key: string): number {
    return dataCount(this.notification(), key);
  }
}
