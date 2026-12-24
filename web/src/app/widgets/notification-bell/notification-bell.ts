import {
  Directive,
  ElementRef,
  ViewContainerRef,
  computed,
  effect,
  inject,
  input,
  untracked,
} from '@angular/core';
import { UnreadNotifications } from '../../core/notifications/unread-notifications';
import { TenantService } from '../../core/tenant/tenant.service';
import { lazyPanel } from '../../shared/ui/lazy-panel';

const POLL_MS = 60_000;

/**
 * Bell button of the sidebar footer, the only entry point to notifications in the sidebar. It polls the unread count of
 * the current client every minute, shows it in its accessible name and as `data-unread` for the dot, and opens a
 * non-modal panel with the inbox and email tabs. The panel ships in its own chunk, requested when the pointer or focus
 * reaches the bell, and closes itself on Escape, an outside click, a resize or when focus leaves it.
 */
@Directive({
  selector: 'button[appNotificationBell]',
  host: {
    'aria-haspopup': 'dialog',
    '[attr.aria-expanded]': 'panel.open()',
    '[attr.aria-controls]': "panel.open() ? 'notificaciones-panel' : null",
    '[attr.aria-label]': 'label()',
    '[attr.title]': 'label()',
    '[attr.data-unread]': 'count() || null',
    '(click)': 'panel.toggle()',
    '(pointerenter)': 'panel.prefetch()',
    '(focus)': 'panel.prefetch()',
  },
})
export class NotificationBell {
  private readonly button = inject<ElementRef<HTMLButtonElement>>(ElementRef).nativeElement;
  private readonly container = inject(ViewContainerRef);
  private readonly unread = inject(UnreadNotifications);
  private readonly tenant = inject(TenantService);

  /** Collapsed sidebar: the panel opens to the right of the bell. */
  readonly rail = input(false);

  protected readonly count = this.unread.count;
  protected readonly label = computed(() =>
    this.count() ? `Notificaciones, ${this.count()} sin leer` : 'Notificaciones',
  );
  protected readonly panel = lazyPanel({
    load: async () => (await import('./notification-bell-panel')).NotificationBellPanel,
    outlet: () => this.container,
    origin: () => this.button,
    rail: this.rail,
  });

  constructor() {
    effect((onCleanup) => {
      if (!this.tenant.current()) {
        this.count.set(0);
        return;
      }
      untracked(() => void this.unread.refresh());
      const timer = setInterval(() => void this.unread.refresh(), POLL_MS);
      onCleanup(() => clearInterval(timer));
    });
  }
}
