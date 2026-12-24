import { Component, effect, inject, signal, untracked } from '@angular/core';
import { RouterLink } from '@angular/router';
import { RadarApi, type UiError, uiError } from '../../core/api/radar-api';
import { UnreadNotifications } from '../../core/notifications/unread-notifications';
import { TenantService } from '../../core/tenant/tenant.service';
import { ErrorBanner } from '../../core/ui/error-banner';
import type {
  NotificationFilter,
  NotificationPage,
  RadarNotification,
} from '../../entities/radar.models';
import {
  EmptyState,
  Icon,
  LatestRequest,
  PageHeader,
  Pager,
  Toolbar,
  rangeLabel,
} from '../../shared/ui';
import { DeliveriesTable } from './deliveries-table';
import { NotificationItem } from './notification-item';

/** Avisos del monitoreo del cliente elegido, con vistas de bandeja, no leídas y archivadas. */
@Component({
  selector: 'app-notifications-page',
  imports: [
    RouterLink,
    ErrorBanner,
    PageHeader,
    EmptyState,
    Pager,
    DeliveriesTable,
    Icon,
    NotificationItem,
    Toolbar,
  ],
  template: `
    <ui-page-header heading="Notificaciones">
      <p>Novedades de las revisiones de monitoreo de {{ tenant.currentName() }}.</p>
      <ui-toolbar actions>
        <button
          type="button"
          class="btn"
          [disabled]="loading()"
          (click)="load(data()?.page?.number ?? 0)"
        >
          <ui-icon name="refresh" /> Actualizar
        </button>
        <button type="button" class="btn" [disabled]="unreadCount() === 0" (click)="markAll()">
          <ui-icon name="check" /> Marcar todas como leídas
        </button>
      </ui-toolbar>
    </ui-page-header>
    @if (error(); as failure) {
      <app-error-banner [error]="failure" [retryable]="true" (retry)="load(0)" />
    }

    <div class="view-switch" role="group" aria-label="Mostrar notificaciones">
      <button type="button" [attr.aria-pressed]="view() === 'inbox'" (click)="setView('inbox')">
        Bandeja
      </button>
      <button type="button" [attr.aria-pressed]="view() === 'unread'" (click)="setView('unread')">
        Sin leer
        @if (unreadCount() > 0) {
          <span class="count">{{ unreadCount() > 99 ? '99+' : unreadCount() }}</span>
        }
      </button>
      <button
        type="button"
        [attr.aria-pressed]="view() === 'archived'"
        (click)="setView('archived')"
      >
        Archivadas
      </button>
    </div>
    <p class="sr-only" role="status">{{ status() }}</p>

    <div class="table-card">
      @if (loading()) {
        <ui-empty-state [live]="true">Cargando…</ui-empty-state>
      } @else if (!data()?.content?.length) {
        @if (view() === 'unread') {
          <ui-empty-state>
            Estás al día: no tienes notificaciones sin leer.
            <button type="button" class="link" (click)="setView('inbox')">Ver todas</button>
          </ui-empty-state>
        } @else if (view() === 'archived') {
          <ui-empty-state>
            No hay notificaciones archivadas. Lo que archives queda aquí para todo el equipo.
            <button type="button" class="link" (click)="setView('inbox')">Ver la bandeja</button>
          </ui-empty-state>
        } @else {
          <ui-empty-state>
            Aún no hay notificaciones. Aparecerán aquí cuando termine una revisión de monitoreo de
            tus terceros. <a routerLink="/monitoreo">Ir a Monitoreo</a>
          </ui-empty-state>
        }
      } @else {
        <ul class="feed" aria-label="Notificaciones">
          @for (n of data()!.content; track n.id) {
            <li
              app-notification-item
              [notification]="n"
              (read)="markRead(n)"
              (archived)="setArchived(n, $event)"
            ></li>
          }
        </ul>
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

    <app-deliveries-table />
  `,
  styles: `
    .view-switch {
      display: inline-flex;
      gap: 2px;
      margin-bottom: var(--space-4);
      padding: 3px;
      background: var(--surface-2);
      border: 1px solid var(--border);
      border-radius: var(--radius-md);
    }
    .view-switch button {
      display: inline-flex;
      align-items: center;
      gap: var(--space-2);
      min-height: 34px;
      padding: 6px 14px;
      border: 0;
      border-radius: var(--radius-sm);
      background: transparent;
      color: var(--muted);
      font: inherit;
      font-weight: 600;
      cursor: pointer;
    }
    .view-switch button:hover {
      color: var(--text);
    }
    .view-switch button[aria-pressed='true'] {
      background: var(--surface);
      color: var(--text);
      box-shadow: var(--shadow-sm);
    }
    .count {
      min-width: 1.25rem;
      padding: 0 6px;
      border-radius: 999px;
      background: var(--danger);
      color: var(--on-danger);
      font-size: 0.75rem;
      font-variant-numeric: tabular-nums;
      text-align: center;
    }
    .feed {
      margin: 0;
      padding: 0;
      list-style: none;
    }
    .link {
      padding: 0;
      border: 0;
      background: none;
      color: var(--info);
      font: inherit;
      text-decoration: underline;
      cursor: pointer;
    }
    @media (max-width: 600px) {
      .view-switch button {
        min-height: 44px;
      }
    }
  `,
})
export class NotificationsPage {
  private readonly api = inject(RadarApi);
  private readonly unreadState = inject(UnreadNotifications);
  protected readonly tenant = inject(TenantService);
  protected readonly data = signal<NotificationPage | null>(null);
  protected readonly unreadCount = this.unreadState.count;
  protected readonly size = signal(10);
  protected readonly view = signal<NotificationFilter>('inbox');
  protected readonly status = signal('');
  private readonly latest = new LatestRequest();
  protected readonly loading = signal(true);
  protected readonly error = signal<UiError | null>(null);

  constructor() {
    effect(() => {
      this.tenant.current();
      untracked(() => void this.load(0));
    });
  }

  protected range(): string {
    const page = this.data()?.page;
    return rangeLabel(
      page ? page.number * page.size : 0,
      page?.size ?? 0,
      page?.totalElements ?? 0,
      'notificaciones',
    );
  }

  protected setView(value: NotificationFilter): void {
    if (this.view() === value) return;
    this.view.set(value);
    void this.load(0);
  }

  protected onSize(size: number): void {
    this.size.set(size);
    void this.load(0);
  }

  protected go(delta: -1 | 1): void {
    void this.load((this.data()?.page.number ?? 0) + delta);
  }

  protected async markRead(n: RadarNotification): Promise<void> {
    if (n.readAt) return;
    try {
      await this.api.markNotificationRead(n.id);
      await this.load(this.data()?.page.number ?? 0);
    } catch (e) {
      this.error.set(uiError(e));
    }
  }

  /** Archivar o devolver a la bandeja cambia para todo el equipo del cliente (ADR 0006). */
  protected async setArchived(n: RadarNotification, archive: boolean): Promise<void> {
    this.status.set('');
    try {
      await (archive ? this.api.archiveNotification(n.id) : this.api.unarchiveNotification(n.id));
      await this.load(this.data()?.page.number ?? 0);
      this.status.set(archive ? 'Notificación archivada.' : 'Notificación devuelta a la bandeja.');
    } catch (e) {
      this.error.set(uiError(e));
    }
  }

  protected async markAll(): Promise<void> {
    try {
      await this.api.markAllNotificationsRead();
      await this.load(0);
    } catch (e) {
      this.error.set(uiError(e));
    }
  }

  /** Recarga la página pedida y el contador de no leídas, que comparte con la campana del menú. */
  protected async load(page: number): Promise<void> {
    this.loading.set(true);
    this.error.set(null);
    void this.unreadState.refresh();
    try {
      const result = await this.latest.run((signal) =>
        this.api.notifications(page, this.size(), this.view(), signal),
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
