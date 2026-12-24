import { NgTemplateOutlet } from '@angular/common';
import {
  ChangeDetectionStrategy,
  Component,
  type ComponentRef,
  ElementRef,
  PendingTasks,
  ViewContainerRef,
  computed,
  effect,
  inject,
  input,
  inputBinding,
  output,
  outputBinding,
  signal,
  untracked,
  viewChild,
} from '@angular/core';
import { AuthService } from '../../core/auth/auth.service';
import { coverOf } from '../../core/tenant/seal';
import { TenantLogos } from '../../core/tenant/tenant-logos';
import { type ContextRef, TenantService } from '../../core/tenant/tenant.service';
import { DirtyGuard } from '../../core/ui/dirty-guard';
import { MOD } from '../../core/ui/mod-key';
import { Seal } from '../../shared/ui/seal';
import type { ContextSwitcher, SwitcherPlace } from './context-switcher';

const GAP = 8;
const MOBILE_QUERY = '(max-width: 900px)';

let nextId = 0;
let panelModule: Promise<typeof import('./context-switcher')> | null = null;
/** El selector llega en su propio fragmento: no pesa en el arranque y se pide al acercarse a la tarjeta. */
const loadPanel = () => (panelModule ??= import('./context-switcher'));

/**
 * Tarjeta de contexto («credencial») de la barra lateral: dónde se está trabajando. La tapa (color) identifica la
 * aplicación y el sello, el cliente. Abre el selector de contexto, salvo para quien solo tiene un cliente.
 */
@Component({
  selector: 'app-context-card',
  imports: [NgTemplateOutlet, Seal],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './context-card.html',
  styleUrl: './context-card.scss',
  host: {
    '[class.rail]': 'rail()',
    '(document:pointerdown)': 'onOutside($event)',
    '(window:resize)': 'close(false)',
  },
})
export class ContextCard {
  protected readonly tenant = inject(TenantService);
  private readonly logos = inject(TenantLogos);
  private readonly auth = inject(AuthService);
  private readonly dirtyGuard = inject(DirtyGuard);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly tasks = inject(PendingTasks);
  private readonly trigger = viewChild<ElementRef<HTMLButtonElement>>('trigger');
  private readonly outlet = viewChild.required('outlet', { read: ViewContainerRef });
  private panel: ComponentRef<ContextSwitcher> | null = null;

  readonly rail = input(false);
  /** Los proyectos del usuario aún no llegan: sin ellos «Sin clientes» sería falso. */
  readonly loading = input(false);
  /** Texto para anunciar el cambio de contexto a lectores de pantalla. */
  readonly switched = output<string>();

  protected readonly mod = MOD;
  protected readonly panelId = `app-context-${nextId++}`;
  protected readonly open = signal(false);
  /** El sello se graba de nuevo solo cuando el usuario cambia de contexto, no al cargar. */
  protected readonly engrave = signal(false);
  private readonly place = signal<SwitcherPlace>({ left: 0, top: 0, mobile: false });

  constructor() {
    // Al reducir o expandir la barra la tarjeta se mueve: el selector abierto quedaría fuera de sitio.
    effect(() => {
      this.rail();
      untracked(() => this.close(false));
    });
  }

  /** Personal de EY: ve aplicaciones y códigos; el cliente ve solo sus clientes. */
  protected readonly ey = computed(() => !this.auth.isClient());
  /** Mismo criterio que la sección Administración del menú. */
  private readonly admin = computed(
    () => this.auth.isAdmin() || (!!this.tenant.devAuth && !this.auth.me()),
  );
  private readonly contexts = computed(() =>
    this.tenant.projects().reduce((sum, p) => sum + p.tenants.length, 0),
  );
  /** El administrador siempre puede abrirlo (para agregar clientes); los demás, si tienen a dónde cambiar. */
  protected readonly switchable = computed(() => this.admin() || this.contexts() > 1);
  protected readonly key = computed(() => `${this.tenant.project()}/${this.tenant.current()}`);
  private readonly app = computed(() =>
    this.tenant.projects().find((p) => p.code === this.tenant.project()),
  );
  protected readonly cover = computed(
    () => `var(--cover-${coverOf(this.tenant.project() ?? '', this.app()?.color)})`,
  );
  protected readonly logo = computed(() => {
    const code = this.tenant.current() ?? '';
    return this.logos.src(code, this.tenant.tenants().find((t) => t.code === code)?.logoVersion);
  });
  protected readonly clientName = computed(() =>
    this.loading() ? 'Cargando…' : (this.tenant.currentName() ?? 'Sin clientes'),
  );
  protected readonly tip = computed(() =>
    this.loading()
      ? 'Cargando contexto…'
      : this.ey()
        ? `${this.clientName()} · ${this.tenant.projectName()}`
        : this.clientName(),
  );
  protected readonly label = computed(() =>
    this.loading()
      ? 'Cargando contexto…'
      : this.ey()
        ? `Contexto: ${this.clientName()} en ${this.tenant.projectName()}. Cambiar`
        : `Cliente: ${this.clientName()}. Cambiar`,
  );

  protected prefetch(): void {
    void loadPanel();
  }

  /** Abre o cierra el selector; también lo usa el atajo Ctrl/⌘ K. */
  toggle(): void {
    const trigger = this.trigger()?.nativeElement;
    if (!trigger) {
      return;
    }
    if (this.open()) {
      this.close(true);
      return;
    }
    const rect = trigger.getBoundingClientRect();
    const side = trigger.closest('.side')?.getBoundingClientRect();
    const mobile = typeof matchMedia === 'function' && matchMedia(MOBILE_QUERY).matches;
    this.place.set(
      mobile
        ? { left: 12, top: 12, mobile }
        : this.rail()
          ? { left: (side?.right ?? rect.right) + GAP, top: rect.top, mobile }
          : { left: rect.left, top: rect.bottom + GAP, mobile },
    );
    this.open.set(true);
    void this.tasks.run(async () => {
      const { ContextSwitcher } = await loadPanel();
      if (!this.open() || this.panel) {
        return;
      }
      this.panel = this.outlet().createComponent(ContextSwitcher, {
        bindings: [
          inputBinding('origin', () => trigger),
          inputBinding('panelId', () => this.panelId),
          inputBinding('place', this.place),
          inputBinding('ey', this.ey),
          inputBinding('admin', this.admin),
          outputBinding<boolean>('closed', (focusTrigger) => this.close(focusTrigger)),
          outputBinding<ContextRef>('chosen', (ref) => void this.choose(ref)),
        ],
      });
    });
  }

  protected close(focusTrigger: boolean): void {
    if (!this.open()) {
      return;
    }
    this.open.set(false);
    this.panel?.destroy();
    this.panel = null;
    if (focusTrigger) {
      this.trigger()?.nativeElement.focus();
    }
  }

  /** Cambiar de contexto recrea la página: antes se pregunta si hay trabajo sin guardar. */
  private async choose(ref: ContextRef): Promise<void> {
    this.close(true);
    if (ref.project === this.tenant.project() && ref.tenant === this.tenant.current()) {
      return;
    }
    if (!(await this.dirtyGuard.confirmDiscard())) {
      return;
    }
    this.engrave.set(true);
    this.tenant.pick(ref.project, ref.tenant);
    const client = this.tenant.currentName();
    this.switched.emit(
      this.ey()
        ? `Ahora trabajas para ${client} en ${this.tenant.projectName()}`
        : `Ahora ves ${client}`,
    );
  }

  protected onOutside(event: PointerEvent): void {
    if (!this.host.nativeElement.contains(event.target as Node)) {
      this.close(false);
    }
  }
}
