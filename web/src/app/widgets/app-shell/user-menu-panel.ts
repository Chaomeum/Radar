import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  Injector,
  afterNextRender,
  computed,
  inject,
  input,
  output,
} from '@angular/core';
import { RouterLink } from '@angular/router';
import { AuthService } from '../../core/auth/auth.service';
import { PortalFlags } from '../../core/config/portal-flags';
import {
  PreferencesService,
  type ThemePreference,
} from '../../core/preferences/preferences.service';

const GAP = 8;

const THEMES: readonly { value: ThemePreference; label: string; icon: string }[] = [
  { value: 'system', label: 'Sistema', icon: 'M3 5h18v11H3zM8 20h8m-4-4v4' },
  {
    value: 'light',
    label: 'Claro',
    icon: 'M12 16a4 4 0 1 0 0-8 4 4 0 0 0 0 8ZM12 2v2m0 16v2M4.9 4.9l1.4 1.4m11.4 11.4 1.4 1.4M2 12h2m16 0h2M4.9 19.1l1.4-1.4M17.7 6.3l1.4-1.4',
  },
  { value: 'dark', label: 'Oscuro', icon: 'M20 14.5A8 8 0 0 1 9.5 4a8 8 0 1 0 10.5 10.5Z' },
];

/**
 * Panel de la cuenta, cargado bajo demanda por `UserMenu`. Recibe el foco al abrirse y pide cerrarse con Escape, con un
 * clic fuera, al cambiar el tamaño de la ventana o al salir con el foco; `closed` indica si el foco debe volver al botón.
 */
@Component({
  selector: 'app-user-menu-panel',
  imports: [RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './user-menu-panel.html',
  styleUrl: './user-menu-panel.scss',
  host: {
    style: 'display: contents',
    '(document:pointerdown)': 'onOutside($event)',
    '(window:resize)': 'closed.emit(false)',
  },
})
export class UserMenuPanel {
  protected readonly auth = inject(AuthService);
  protected readonly prefs = inject(PreferencesService);
  protected readonly flags = inject(PortalFlags);
  private readonly injector = inject(Injector);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);

  readonly origin = input.required<HTMLElement>();
  readonly panelId = input.required<string>();
  readonly rail = input(false);
  readonly name = input('');
  readonly initials = input('');
  readonly role = input('');
  readonly closed = output<boolean>();
  readonly shortcuts = output<void>();
  readonly help = output<void>();

  protected readonly themes = THEMES;
  /** Encima del botón con la barra abierta; a su derecha con la barra reducida. */
  protected readonly place = computed(() => {
    const rect = this.origin().getBoundingClientRect();
    return this.rail()
      ? { left: rect.right + GAP, bottom: Math.max(GAP, innerHeight - rect.bottom) }
      : { left: rect.left, bottom: innerHeight - rect.top + GAP };
  });

  constructor() {
    afterNextRender(() => this.element()?.focus());
  }

  private element(): HTMLElement | null {
    return this.host.nativeElement.querySelector<HTMLElement>('.me');
  }

  /** El botón se encarga de su propio clic (alternar). */
  protected onOutside(event: PointerEvent): void {
    const target = event.target as Node;
    if (!this.element()?.contains(target) && !this.origin().contains(target)) {
      this.closed.emit(false);
    }
  }

  /** Tab fuera del panel lo cierra; el botón se encarga de su propio clic (alternar). */
  protected onFocusOut(event: FocusEvent): void {
    const next = event.relatedTarget as Node | null;
    if (next && !this.element()?.contains(next) && next !== this.origin()) {
      this.closed.emit(false);
    }
  }

  /** Grupo de radio: las flechas mueven y eligen a la vez, como en un grupo nativo. */
  protected onThemeKey(event: KeyboardEvent): void {
    const step = { ArrowRight: 1, ArrowDown: 1, ArrowLeft: -1, ArrowUp: -1 }[event.key];
    if (!step) {
      return;
    }
    event.preventDefault();
    const index = THEMES.findIndex((t) => t.value === this.prefs.theme());
    const next = THEMES[(index + step + THEMES.length) % THEMES.length];
    this.prefs.setTheme(next.value);
    afterNextRender(
      () =>
        this.element()?.querySelector<HTMLElement>(`[data-theme-option="${next.value}"]`)?.focus(),
      { injector: this.injector },
    );
  }

  protected logout(): void {
    this.closed.emit(false);
    this.auth.logout();
  }
}
