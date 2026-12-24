import {
  ChangeDetectionStrategy,
  Component,
  type ElementRef,
  ViewContainerRef,
  computed,
  inject,
  input,
  inputBinding,
  output,
  outputBinding,
  viewChild,
} from '@angular/core';
import { AuthService } from '../../core/auth/auth.service';
import { roleLabel } from '../../core/auth/role-label';
import { HelpService } from '../../core/help/help.service';
import { lazyPanel } from '../../shared/ui/lazy-panel';

let nextId = 0;

/**
 * Cuenta en el pie de la barra lateral. El botón abre un panel no modal (tema, Configuración, atajos, Ayuda, Cerrar sesión)
 * que se coloca y se cierra solo: con Escape, con un clic fuera, al cambiar el tamaño de la ventana o al salir con el foco.
 */
@Component({
  selector: 'app-user-menu',
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './user-menu.html',
  styleUrl: './user-menu.scss',
  host: { '[class.rail]': 'rail()' },
})
export class UserMenu {
  private readonly auth = inject(AuthService);
  private readonly help = inject(HelpService);
  private readonly trigger = viewChild.required<ElementRef<HTMLButtonElement>>('trigger');
  private readonly outlet = viewChild.required('outlet', { read: ViewContainerRef });

  /** Barra lateral reducida: solo el avatar, y el panel se abre a la derecha. */
  readonly rail = input(false);
  readonly shortcuts = output<void>();

  protected readonly panelId = `app-user-menu-${nextId++}`;
  protected readonly name = computed(() => {
    const me = this.auth.me();
    return me?.displayName || me?.email || 'Usuario';
  });
  protected readonly role = computed(() => roleLabel(this.auth.me()?.role ?? null));
  protected readonly photo = this.auth.photo;
  protected readonly initials = computed(() =>
    this.name()
      .split(/[\s.@_-]+/)
      .filter(Boolean)
      .slice(0, 2)
      .map((word) => word[0].toUpperCase())
      .join(''),
  );

  /** El panel llega en su propio fragmento: no pesa en el arranque y se pide al acercarse al botón. */
  protected readonly panel = lazyPanel({
    load: async () => (await import('./user-menu-panel')).UserMenuPanel,
    outlet: this.outlet,
    origin: () => this.trigger().nativeElement,
    rail: this.rail,
    bindings: () => [
      inputBinding('panelId', () => this.panelId),
      inputBinding('name', this.name),
      inputBinding('initials', this.initials),
      inputBinding('role', this.role),
      outputBinding('shortcuts', () => {
        this.panel.close(false);
        this.shortcuts.emit();
      }),
      // Focus goes back to the trigger first, so the help panel returns it there when it closes.
      outputBinding('help', () => {
        this.panel.close(true);
        this.help.show();
      }),
    ],
  });
}
