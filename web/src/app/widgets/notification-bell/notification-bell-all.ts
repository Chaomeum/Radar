import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  computed,
  inject,
  output,
  signal,
} from '@angular/core';
import { Router } from '@angular/router';
import { RadarApi, type UiError, uiError } from '../../core/api/radar-api';
import { FechaPipe } from '../../core/format/radar-date';
import { UnreadNotifications } from '../../core/notifications/unread-notifications';
import { TenantLogos } from '../../core/tenant/tenant-logos';
import { TenantService } from '../../core/tenant/tenant.service';
import {
  notificationHasNews,
  notificationOrigin,
  notificationRunQuery,
  notificationTitle,
} from '../../entities/notification-summary';
import type { AdminNotification, TenantUnreadCount } from '../../entities/radar.models';
import { Seal } from '../../shared/ui/seal';

const LATEST = 8;

const path = (url: string) => url.split(/[?#]/)[0];

/**
 * Cross-client inbox of the bell panel, only for EY admins: the latest notifications of every active client with its
 * name and seal, and the clients with unread notifications as filters. Marking read goes through the client's own
 * endpoint with its `X-Radar-Tenant`, so read state stays shared by that client's team (ADR 0006). Opening one switches
 * to its client first, when the admin can work with it.
 */
@Component({
  selector: 'app-notification-bell-all',
  imports: [FechaPipe, Seal],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './notification-bell-all.html',
  styleUrls: ['./notification-bell-panel.scss', './notification-bell-all.scss'],
  host: { style: 'display: contents' },
})
export class NotificationBellAll {
  private readonly api = inject(RadarApi);
  private readonly router = inject(Router);
  private readonly destroyRef = inject(DestroyRef);
  private readonly logos = inject(TenantLogos);
  private readonly tenant = inject(TenantService);
  private readonly unread = inject(UnreadNotifications);

  /** Asks the panel to close; `true` when focus must return to the bell. */
  readonly closed = output<boolean>();

  /** `null` until the first page arrives. */
  protected readonly items = signal<AdminNotification[] | null>(null);
  protected readonly counts = signal<TenantUnreadCount[]>([]);
  protected readonly error = signal<UiError | null>(null);
  /** Client whose notifications are shown; `null` for all of them. */
  protected readonly client = signal<string | null>(null);
  protected readonly failure = signal('');
  protected readonly status = signal('');
  protected readonly total = computed(() => this.counts().reduce((sum, c) => sum + c.count, 0));
  protected readonly title = notificationTitle;
  protected readonly runOrigin = notificationOrigin;
  protected readonly hasNews = notificationHasNews;

  constructor() {
    void this.load();
  }

  protected async load(): Promise<void> {
    this.error.set(null);
    try {
      const [page, counts] = await Promise.all([
        this.api.adminNotifications(0, LATEST, { tenantId: this.client() }),
        this.api.adminUnreadCounts(),
      ]);
      this.items.set(page.content);
      this.counts.set(counts);
    } catch (e) {
      this.error.set(uiError(e));
    }
  }

  protected filter(tenantId: string | null): void {
    if (this.client() === tenantId) {
      return;
    }
    this.client.set(tenantId);
    this.items.set(null);
    void this.load();
  }

  /** Logo of the client when the admin's projects know it; otherwise its seal. */
  protected logo(code: string): string | null {
    const known = this.tenant
      .projects()
      .flatMap((p) => p.tenants)
      .find((t) => t.code === code);
    return this.logos.src(code, known?.logoVersion);
  }

  /** Marks one notification read for its client's team; focus stays on that notification. */
  protected async markRead(n: AdminNotification, item: HTMLElement): Promise<void> {
    this.failure.set('');
    this.status.set('');
    try {
      await this.api.markNotificationRead(n.id, n.tenantCode);
      item.querySelector<HTMLElement>('.go')?.focus();
      this.read(n);
      this.status.set(`Notificación marcada como leída para el equipo de ${n.tenantName}.`);
    } catch (e) {
      this.failure.set(`No pudimos marcarla como leída. ${uiError(e).message}`);
    }
  }

  /** Marks the notification read, switches to its client and opens it where the Notificaciones page would. */
  protected async go(n: AdminNotification): Promise<void> {
    this.failure.set('');
    if (!n.readAt) {
      try {
        await this.api.markNotificationRead(n.id, n.tenantCode);
        this.read(n);
      } catch {
        // Opening the notification matters more than its read mark; the page can still mark it later.
      }
    }
    this.tenant.adopt(n.tenantCode);
    if (this.tenant.current() !== n.tenantCode) {
      this.failure.set(
        `No puedes abrir ${n.tenantName} desde el portal: no está en ninguna de tus aplicaciones.`,
      );
      return;
    }
    const query = notificationRunQuery(n);
    const before = path(this.router.url);
    await this.router.navigate([query ? '/monitoreo' : '/notificaciones'], {
      queryParams: query ?? undefined,
    });
    if (!this.destroyRef.destroyed) {
      this.closed.emit(path(this.router.url) === before);
    }
  }

  private read(n: AdminNotification): void {
    if (n.tenantCode === this.tenant.current()) {
      void this.unread.refresh();
    }
    const readAt = new Date().toISOString();
    this.items.update((list) => list?.map((x) => (x.id === n.id ? { ...x, readAt } : x)) ?? null);
    this.counts.update((list) =>
      list
        .map((c) => (c.tenantId === n.tenantId ? { ...c, count: c.count - 1 } : c))
        .filter((c) => c.count > 0 || c.tenantId === this.client()),
    );
  }
}
