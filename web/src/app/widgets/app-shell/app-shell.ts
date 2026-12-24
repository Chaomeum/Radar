import { CdkTrapFocus } from '@angular/cdk/a11y';
import {
  Component,
  DestroyRef,
  ElementRef,
  type ComponentRef,
  Injector,
  OnInit,
  PendingTasks,
  ViewContainerRef,
  afterNextRender,
  computed,
  effect,
  inject,
  outputBinding,
  signal,
  viewChild,
} from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { NavigationEnd, Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { filter, map, pairwise } from 'rxjs';
import { RadarApi, type UiError, uiError } from '../../core/api/radar-api';
import { AuthService } from '../../core/auth/auth.service';
import { HelpService } from '../../core/help/help.service';
import { PreferencesService } from '../../core/preferences/preferences.service';
import { TenantService } from '../../core/tenant/tenant.service';
import { TenantSwitch } from '../../core/tenant/tenant-switch';
import { ConfirmDialog } from '../../core/ui/confirm-dialog';
import { ErrorBanner } from '../../core/ui/error-banner';
import { NotificationBell } from '../notification-bell/notification-bell';
import { AppShortcuts } from './app-shortcuts';
import { ContextCard } from './context-card';
import type { HelpPanel } from './help-panel';
import { ADMIN_ITEMS, CLIENT_NAV, type NavGroup, PICK_NAV, USERS_ITEM } from './nav-items';
import { UserMenu } from './user-menu';

/** Mismo corte que `app-shell.scss`: por debajo la barra lateral es un panel que se abre sobre la página. */
const MOBILE_QUERY = '(max-width: 900px)';

const isAdminUrl = (url: string) =>
  url.startsWith('/aplicaciones') ||
  url.startsWith('/clientes') ||
  url.startsWith('/ejecuciones') ||
  url.startsWith('/integracion') ||
  url.startsWith('/usuarios') ||
  url.startsWith('/configuracion');

/** Cliente que trae el enlace con el que se abrió el portal (los correos lo agregan como `?cliente=`). */
const linkedTenant = () => new URLSearchParams(location.search).get('cliente');

@Component({
  selector: 'app-shell',
  imports: [
    RouterOutlet,
    RouterLink,
    RouterLinkActive,
    ConfirmDialog,
    ErrorBanner,
    NotificationBell,
    CdkTrapFocus,
    UserMenu,
    AppShortcuts,
    ContextCard,
  ],
  templateUrl: './app-shell.html',
  styleUrl: './app-shell.scss',
  host: { '[class.rail]': 'rail()' },
})
export class AppShell implements OnInit {
  protected readonly tenant = inject(TenantService);
  protected readonly switching = inject(TenantSwitch);
  protected readonly auth = inject(AuthService);
  private readonly api = inject(RadarApi);
  private readonly router = inject(Router);
  private readonly prefs = inject(PreferencesService);
  private readonly help = inject(HelpService);
  private readonly injector = inject(Injector);

  protected readonly projectsError = signal<UiError | null>(null);
  protected readonly navOpen = signal(false);
  protected readonly announcement = signal('');
  /** Preferencia de escritorio: barra lateral reducida a iconos. Se recuerda entre sesiones. */
  protected readonly collapsed = this.prefs.rail;
  protected readonly mobile = signal(false);
  protected readonly rail = computed(() => this.collapsed() && !this.mobile());
  /** En pantallas pequeñas la navegación abierta es un panel modal sobre la página. */
  protected readonly drawerOpen = computed(() => this.navOpen() && this.mobile());
  private readonly contextCard = viewChild(ContextCard);
  private readonly pickerHost = viewChild('pickerHost', { read: ViewContainerRef });
  private readonly helpHost = viewChild.required('helpHost', { read: ViewContainerRef });
  private readonly shortcuts = viewChild.required(AppShortcuts);
  private readonly menuButton = viewChild<ElementRef<HTMLButtonElement>>('menuButton');
  private readonly closeButton = viewChild<ElementRef<HTMLButtonElement>>('closeButton');
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  /** Los clientes no eligen aplicación: están atados a sus propios clientes. */
  protected readonly showContext = computed(
    () => (!!this.tenant.devAuth || this.auth.enabled()) && !this.auth.isClient(),
  );
  protected readonly showAdmin = computed(
    () => this.auth.isAdmin() || (!!this.tenant.devAuth && !this.auth.me()),
  );
  /** `GET /me/projects` en curso: hasta que responda no se sabe qué proyecto ni qué cliente mostrar. */
  protected readonly loadingProjects = signal(false);
  /** Las páginas de administración no dependen del contexto y no esperan a los proyectos; el cliente no las usa. */
  protected readonly waiting = computed(
    () => this.loadingProjects() && (this.auth.isClient() || !this.inAdmin()),
  );
  /** Hasta que el administrador elige aplicación y cliente solo ve las secciones globales. */
  protected readonly scoped = computed(() => !this.showContext() || this.tenant.picked());
  /** El administrador elige primero un cliente; hasta entonces ve el selector. */
  protected readonly needsPick = computed(
    () => this.showContext() && !this.tenant.picked() && !this.inAdmin(),
  );
  protected readonly navGroups = computed<readonly NavGroup[]>(() => {
    const groups = this.scoped() ? CLIENT_NAV : PICK_NAV;
    if (!this.showAdmin()) {
      return groups;
    }
    const items =
      this.auth.enabled() || this.tenant.devAuth ? [...ADMIN_ITEMS, USERS_ITEM] : ADMIN_ITEMS;
    return [...groups, { title: 'Administración', items }];
  });

  protected readonly inAdmin = toSignal(
    this.router.events.pipe(
      filter((event): event is NavigationEnd => event instanceof NavigationEnd),
      map((event) => isAdminUrl(event.urlAfterRedirects)),
    ),
    { initialValue: isAdminUrl(this.router.url) },
  );

  // Al cambiar de proyecto o de cliente se recrea la página para que recargue sus datos.
  protected readonly context = computed(() => `${this.tenant.project()}/${this.tenant.current()}`);

  ngOnInit(): void {
    this.loadProjects();
  }

  protected loadProjects(): void {
    this.projectsError.set(null);
    if ((this.auth.enabled() || this.auth.isClient()) && !this.auth.denied()) {
      this.loadingProjects.set(true);
      void this.api
        .myProjects()
        .then((projects) => {
          this.tenant.setProjects(projects);
          this.tenant.adopt(linkedTenant());
        })
        .catch((e) => this.projectsError.set(uiError(e)))
        .finally(() => this.loadingProjects.set(false));
    }
  }

  constructor() {
    // Solo en desarrollo local: no es parte del portal, así que flota fuera de la barra y no pesa en el arranque.
    if (this.tenant.devAuth) {
      const container = inject(ViewContainerRef);
      const destroyRef = inject(DestroyRef);
      void import('./dev-bar').then(({ DevBar }) => {
        if (!destroyRef.destroyed) {
          container.createComponent(DevBar);
        }
      });
    }
    // La primera pantalla del administrador va en su propio fragmento: los clientes nunca la cargan.
    effect((onCleanup) => {
      const host = this.pickerHost();
      if (!host) {
        return;
      }
      // Si el hueco desaparece (o el shell se destruye) antes de que llegue el fragmento, no se crea.
      let live = true;
      onCleanup(() => (live = false));
      void import('../../pages/client-picker/client-picker').then(({ ClientPicker }) => {
        if (live) {
          host.createComponent(ClientPicker);
        }
      });
    });
    // «Ayuda» ships in its own chunk too: it is requested the first time it opens.
    const tasks = inject(PendingTasks);
    effect((onCleanup) => {
      if (!this.help.opened()) {
        return;
      }
      const host = this.helpHost();
      let panel: ComponentRef<HelpPanel> | null = null;
      let live = true;
      onCleanup(() => {
        live = false;
        panel?.destroy();
      });
      void tasks.run(async () => {
        const { HelpPanel } = await import('./help-panel');
        if (live) {
          panel = host.createComponent(HelpPanel, {
            bindings: [outputBinding('shortcuts', () => this.openShortcutsFromHelp())],
          });
        }
      });
    });
    const query = typeof matchMedia === 'function' ? matchMedia(MOBILE_QUERY) : null;
    if (query) {
      this.mobile.set(query.matches);
      const onChange = (event: MediaQueryListEvent) => {
        this.mobile.set(event.matches);
        this.navOpen.set(false);
      };
      query.addEventListener('change', onChange);
      inject(DestroyRef).onDestroy(() => query.removeEventListener('change', onChange));
    }
    // Con el panel abierto la página de detrás no se desplaza.
    effect((onCleanup) => {
      if (this.drawerOpen()) {
        document.documentElement.style.overflow = 'hidden';
        onCleanup(() => (document.documentElement.style.overflow = ''));
      }
    });
    // En cada navegación el foco pasa al título de la página y se anuncia, como lo haría una carga completa.
    // Si solo cambian los parámetros (filtros, páginas, `?agregar=`) la página sigue siendo la misma: el foco no se mueve.
    this.router.events
      .pipe(
        filter((e): e is NavigationEnd => e instanceof NavigationEnd),
        map((e) => e.urlAfterRedirects.split(/[?#]/)[0]),
        pairwise(),
        filter(([before, after]) => before !== after),
        takeUntilDestroyed(),
      )
      .subscribe(() => {
        this.navOpen.set(false);
        this.help.hide();
        setTimeout(() => {
          const heading = this.host.nativeElement.querySelector<HTMLElement>('main h1');
          if (heading) {
            heading.tabIndex = -1;
            heading.focus({ preventScroll: false });
            this.announcement.set(heading.textContent?.trim() ?? '');
          }
        });
      });
  }

  /** After «Ayuda» closes and returns focus to its opener, so the shortcuts dialog returns focus there too. */
  private openShortcutsFromHelp(): void {
    this.help.hide();
    afterNextRender(() => void this.shortcuts().show(), { injector: this.injector });
  }

  protected reload(): void {
    window.location.reload();
  }

  protected skipToContent(event: Event): void {
    event.preventDefault();
    this.host.nativeElement.querySelector<HTMLElement>('#contenido')?.focus();
  }

  protected openNav(): void {
    this.navOpen.set(true);
    setTimeout(() => this.closeButton()?.nativeElement.focus());
  }

  protected closeNav(): void {
    if (this.drawerOpen()) {
      this.navOpen.set(false);
      // Tras el siguiente render: hasta entonces la barra superior sigue `inert` y no acepta el foco.
      setTimeout(() => this.menuButton()?.nativeElement.focus());
    }
  }

  protected toggleRail(): void {
    this.prefs.setRail(!this.collapsed());
  }

  /** El atajo `[` solo tiene sentido en escritorio, donde existe la barra reducida. */
  protected onRailShortcut(): void {
    if (!this.mobile()) {
      this.toggleRail();
    }
  }

  /** Ctrl/⌘ K. En móvil la tarjeta vive en el panel de navegación: primero se abre el panel. */
  protected onContextShortcut(): void {
    if (this.mobile() && !this.navOpen()) {
      this.navOpen.set(true);
      setTimeout(() => this.contextCard()?.toggle());
      return;
    }
    this.contextCard()?.toggle();
  }

  /** Tras cambiar de contexto se anuncia; en móvil se cierra el panel para ver la página nueva. */
  protected onSwitched(message: string): void {
    this.announcement.set(message);
    this.closeNav();
  }
}
