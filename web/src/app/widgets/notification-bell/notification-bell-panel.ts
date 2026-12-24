import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  ElementRef,
  Injector,
  afterNextRender,
  computed,
  effect,
  inject,
  input,
  output,
  signal,
} from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { RadarApi, type UiError, uiError } from '../../core/api/radar-api';
import { AuthService } from '../../core/auth/auth.service';
import { FechaPipe } from '../../core/format/radar-date';
import { UnreadNotifications } from '../../core/notifications/unread-notifications';
import { TenantService } from '../../core/tenant/tenant.service';
import { EMAIL_STATUS } from '../../entities/labels';
import {
  notificationHasNews,
  notificationOrigin,
  notificationRunQuery,
  notificationTitle,
} from '../../entities/notification-summary';
import type { EmailDelivery, RadarNotification } from '../../entities/radar.models';
import { NotificationBellAll } from './notification-bell-all';

const GAP = 8;
const WIDTH = 400;
const MAX_HEIGHT = 560;
const LATEST = 8;

type Tab = 'inbox' | 'mail' | 'archive';
const TABS: readonly { id: Tab; label: string }[] = [
  { id: 'inbox', label: 'Bandeja' },
  { id: 'mail', label: 'Correo' },
  { id: 'archive', label: 'Archivo' },
];

const path = (url: string) => url.split(/[?#]/)[0];

/**
 * Notifications of the current client, loaded on demand by `NotificationBell`, in three tabs: the in-app inbox, the
 * monitoring summary emails sent to the team and the archive (both fetched the first time their tab opens). It focuses
 * the selected tab when it opens and asks to close on Escape, an outside click, a resize or when focus leaves it;
 * `closed` tells whether focus must return to the bell. Read and archived states are shared by the whole client team
 * (ADR 0006). EY admins can also switch the inbox to every client (`NotificationBellAll`).
 */
@Component({
  selector: 'app-notification-bell-panel',
  imports: [RouterLink, FechaPipe, NotificationBellAll],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './notification-bell-panel.html',
  styleUrl: './notification-bell-panel.scss',
  host: {
    style: 'display: contents',
    '(document:pointerdown)': 'onOutside($event)',
    '(window:resize)': 'closed.emit(false)',
  },
})
export class NotificationBellPanel {
  private readonly api = inject(RadarApi);
  private readonly router = inject(Router);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly destroyRef = inject(DestroyRef);
  private readonly injector = inject(Injector);
  protected readonly unread = inject(UnreadNotifications);
  protected readonly tenant = inject(TenantService);

  readonly origin = input.required<HTMLElement>();
  readonly rail = input(false);
  readonly closed = output<boolean>();

  protected readonly tabs = TABS;
  protected readonly tab = signal<Tab>('inbox');
  /** EY admins may switch the inbox to every client's notifications; nobody else sees the switch. */
  protected readonly admin = inject(AuthService).isAdmin;
  protected readonly allClients = signal(false);

  /** `null` until the first page arrives. */
  protected readonly items = signal<RadarNotification[] | null>(null);
  protected readonly error = signal<UiError | null>(null);
  /** `null` until the Correo tab is opened and its first page arrives. */
  protected readonly mail = signal<EmailDelivery[] | null>(null);
  protected readonly mailError = signal<UiError | null>(null);
  /** `null` until the Archivo tab is opened and its first page arrives. */
  protected readonly archived = signal<RadarNotification[] | null>(null);
  protected readonly archivedError = signal<UiError | null>(null);
  private readonly requested = new Set<Tab>(['inbox']);

  protected readonly failure = signal('');
  protected readonly status = signal('');
  protected readonly busy = signal(false);
  protected readonly hasUnread = computed(
    () => this.unread.count() > 0 || !!this.items()?.some((n) => !n.readAt),
  );
  protected readonly title = notificationTitle;
  protected readonly runOrigin = notificationOrigin;
  protected readonly hasNews = notificationHasNews;
  protected readonly mailStatus = EMAIL_STATUS;

  /** Above the bell with the sidebar open; to its right with the sidebar collapsed. Never off-screen. */
  protected readonly place = computed(() => {
    const rect = this.origin().getBoundingClientRect();
    const width = Math.min(WIDTH, innerWidth - 2 * GAP);
    const bottom = this.rail()
      ? Math.max(GAP, innerHeight - rect.bottom)
      : innerHeight - rect.top + GAP;
    const left = this.rail()
      ? rect.right + GAP
      : Math.max(GAP, Math.min(rect.left, innerWidth - width - GAP));
    return { left, bottom, width, maxHeight: Math.min(MAX_HEIGHT, innerHeight - bottom - GAP) };
  });

  constructor() {
    // The lists belong to one client: switching clients closes the panel instead of mixing the two.
    const opened = this.tenant.current();
    effect(() => {
      if (this.tenant.current() !== opened) {
        this.closed.emit(false);
      }
    });
    void this.load();
    afterNextRender(() => this.tabButton(this.tab())?.focus());
    // The underline follows the selected tab (and its width as the unread count changes).
    effect(() => {
      this.tab();
      this.unread.count();
      afterNextRender(() => this.placeInk(), { injector: this.injector });
    });
  }

  /** Moves the underline under the selected tab; the first time without motion. */
  private placeInk(): void {
    const tab = this.tabButton(this.tab());
    const ink = this.host.nativeElement.querySelector<HTMLElement>('.ink');
    if (!tab || !ink) {
      return;
    }
    ink.style.setProperty('--x', `${tab.offsetLeft}px`);
    ink.style.setProperty('--w', `${tab.offsetWidth}px`);
    if (!ink.classList.contains('ready')) {
      void ink.offsetWidth;
      ink.classList.add('ready');
    }
  }

  /** Selecting a tab shows its list; Correo and Archivo load theirs the first time. */
  protected select(tab: Tab, focus = false): void {
    this.tab.set(tab);
    if (!this.requested.has(tab)) {
      this.requested.add(tab);
      void (tab === 'mail' ? this.loadMail() : this.loadArchived());
    }
    if (focus) {
      this.tabButton(tab)?.focus();
    }
  }

  /** Arrow keys move between tabs (wrapping), Home and End go to the ends; selection follows focus. */
  protected onTabKey(event: KeyboardEvent, index: number): void {
    const last = TABS.length - 1;
    const next =
      event.key === 'ArrowRight'
        ? (index + 1) % TABS.length
        : event.key === 'ArrowLeft'
          ? (index + last) % TABS.length
          : event.key === 'Home'
            ? 0
            : event.key === 'End'
              ? last
              : -1;
    if (next < 0) {
      return;
    }
    event.preventDefault();
    this.select(TABS[next].id, true);
  }

  /** Reloads the inbox without blanking it, and the unread count shared with the bell and the page. */
  protected async load(): Promise<void> {
    this.error.set(null);
    void this.unread.refresh();
    try {
      const page = await this.api.notifications(0, LATEST, 'inbox');
      this.items.set(page.content);
    } catch (e) {
      this.error.set(uiError(e));
    }
  }

  protected async loadMail(): Promise<void> {
    this.mailError.set(null);
    try {
      const page = await this.api.emailDeliveries(0, LATEST, null, null);
      this.mail.set(page.content);
    } catch (e) {
      this.mailError.set(uiError(e));
    }
  }

  protected async loadArchived(): Promise<void> {
    this.archivedError.set(null);
    try {
      const page = await this.api.notifications(0, LATEST, 'archived');
      this.archived.set(page.content);
    } catch (e) {
      this.archivedError.set(uiError(e));
    }
  }

  /** Marks the notification read, then opens it where the Notificaciones page would. */
  protected async go(n: RadarNotification): Promise<void> {
    if (!n.readAt) {
      try {
        await this.api.markNotificationRead(n.id);
        void this.unread.refresh();
      } catch {
        // Opening the notification matters more than its read mark; the page can still mark it later.
      }
    }
    const query = notificationRunQuery(n);
    const before = path(this.router.url);
    await this.router.navigate([query ? '/monitoreo' : '/notificaciones'], {
      queryParams: query ?? undefined,
    });
    // Dismissed while navigating: the panel is gone and has nothing to report.
    if (!this.destroyRef.destroyed) {
      this.closed.emit(path(this.router.url) === before);
    }
  }

  /** Marks one notification read without leaving the panel; focus stays on that notification. */
  protected async markRead(n: RadarNotification, item: HTMLElement): Promise<void> {
    this.failure.set('');
    this.status.set('');
    try {
      await this.api.markNotificationRead(n.id);
      // Before its button disappears, so focus is not lost.
      item.querySelector<HTMLElement>('.go')?.focus();
      const readAt = new Date().toISOString();
      this.items.update((list) => list?.map((x) => (x.id === n.id ? { ...x, readAt } : x)) ?? null);
      void this.unread.refresh();
      this.status.set('Notificación marcada como leída para el equipo.');
    } catch (e) {
      this.failure.set(`No pudimos marcarla como leída. ${uiError(e).message}`);
    }
  }

  /** Archives one notification (or returns it to the inbox) for the whole team without leaving the panel. */
  protected async setArchived(
    n: RadarNotification,
    row: HTMLElement,
    archive: boolean,
  ): Promise<void> {
    this.failure.set('');
    this.status.set('');
    try {
      await (archive ? this.api.archiveNotification(n.id) : this.api.unarchiveNotification(n.id));
      // Before its row disappears, so focus is not lost: the next notification, else the list.
      const next = row.nextElementSibling ?? row.previousElementSibling;
      (next?.querySelector<HTMLElement>('.go') ?? this.list())?.focus();
      (archive ? this.items : this.archived).update((l) => l?.filter((x) => x.id !== n.id) ?? null);
      // Both lists show the latest page: reload them to fill the gap and bring the moved notification in.
      void this.load();
      if (this.requested.has('archive')) {
        void this.loadArchived();
      }
      this.status.set(
        archive
          ? 'Notificación archivada para el equipo.'
          : 'Notificación devuelta a la bandeja para el equipo.',
      );
    } catch (e) {
      const action = archive ? 'archivarla' : 'devolverla a la bandeja';
      this.failure.set(`No pudimos ${action}. ${uiError(e).message}`);
    }
  }

  protected async markAll(): Promise<void> {
    this.busy.set(true);
    this.failure.set('');
    this.status.set('');
    try {
      await this.api.markAllNotificationsRead();
      await this.load();
      this.status.set('Todas las notificaciones quedaron marcadas como leídas para el equipo.');
    } catch (e) {
      this.failure.set(`No pudimos marcarlas como leídas. ${uiError(e).message}`);
    } finally {
      this.busy.set(false);
    }
  }

  /** A link to the page already shown does not navigate, so focus goes back to the bell. */
  protected onPage(target: string): boolean {
    return path(this.router.url) === target;
  }

  /** Escape closes only this panel, not the mobile navigation drawer around it. */
  protected onEscape(event: Event): void {
    event.stopPropagation();
    this.closed.emit(true);
  }

  /** The bell handles its own click (toggle). */
  protected onOutside(event: PointerEvent): void {
    const target = event.target as Node;
    if (!this.element()?.contains(target) && !this.origin().contains(target)) {
      this.closed.emit(false);
    }
  }

  /** Tabbing out of the panel closes it; the bell handles its own click (toggle). */
  protected onFocusOut(event: FocusEvent): void {
    const next = event.relatedTarget as Node | null;
    if (next && !this.element()?.contains(next) && next !== this.origin()) {
      this.closed.emit(false);
    }
  }

  private tabButton(tab: Tab): HTMLButtonElement | null {
    return this.host.nativeElement.querySelector<HTMLButtonElement>(`#notificaciones-tab-${tab}`);
  }

  private list(): HTMLElement | null {
    return this.host.nativeElement.querySelector<HTMLElement>('[role="tabpanel"]');
  }

  private element(): HTMLElement | null {
    return this.host.nativeElement.querySelector<HTMLElement>('.pop');
  }
}
