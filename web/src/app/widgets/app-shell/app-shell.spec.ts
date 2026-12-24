import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { environment } from '../../../environments/environment';
import { RadarApi } from '../../core/api/radar-api';
import { AuthService } from '../../core/auth/auth.service';
import { type ProjectOption, TenantService } from '../../core/tenant/tenant.service';
import { stubLocalStorage } from '../../../testing/storage';
import { AppShell } from './app-shell';

@Component({ template: '<h1>Página</h1>' })
class TitledPage {}

function render(
  role: 'Admin' | 'Client',
  persona: string,
  projects: ProjectOption[] = [],
  { enabled = false, myProjects = () => Promise.resolve(projects) } = {},
) {
  const auth = {
    me: signal({ role, displayName: 'Ana', email: 'a@ey.com' }),
    photo: signal(null),
    persona: signal(persona),
    enabled: signal(enabled),
    denied: signal(false),
    error: signal(null),
    isAdmin: () => role === 'Admin',
    isClient: () => role === 'Client',
    switchPersona: vi.fn(),
    logout: vi.fn(),
  };
  TestBed.configureTestingModule({
    providers: [
      provideRouter([]),
      { provide: AuthService, useValue: auth },
      {
        provide: RadarApi,
        useValue: {
          myProjects,
          adminApplications: () => Promise.resolve([]),
          adminTenants: () => Promise.resolve([]),
        },
      },
    ],
  });
  const fixture = TestBed.createComponent(AppShell);
  document.body.appendChild(fixture.nativeElement);
  fixture.detectChanges();
  return { fixture, el: fixture.nativeElement as HTMLElement, auth };
}

/** La barra de desarrollo llega en su propio fragmento, fuera del portal. */
const devSelect = () =>
  vi.waitFor(() => {
    const select = document.querySelector<HTMLSelectElement>('#persona');
    if (!select) {
      throw new Error('La barra de desarrollo aún no cargó');
    }
    return select;
  });

describe('AppShell (identidad de desarrollo)', () => {
  const devAuth = environment.devAuth;

  beforeEach(() => {
    stubLocalStorage();
    environment.devAuth = {
      application: 'radar-dev-local',
      tenants: [{ code: 'demo-a', name: 'A' }],
    };
  });

  afterEach(() => {
    environment.devAuth = devAuth;
    vi.unstubAllGlobals();
    document.querySelectorAll('app-dev-bar').forEach((n) => n.remove());
  });

  it('como cliente el selector sigue visible, marca al cliente y permite volver al administrador', async () => {
    const { fixture, auth } = render('Client', 'dev.client@radar.local');
    const select = await devSelect();
    fixture.detectChanges();

    expect(select.value).toBe('dev.client@radar.local');

    select.value = 'dev.admin@radar.local';
    select.dispatchEvent(new Event('change'));
    expect(auth.switchPersona).toHaveBeenCalledWith('dev.admin@radar.local');
    fixture.destroy();
    fixture.nativeElement.remove();
  });

  it('como administrador el selector marca al administrador', async () => {
    const { fixture } = render('Admin', 'dev.admin@radar.local');
    const select = await devSelect();
    fixture.detectChanges();

    expect(select.value).toBe('dev.admin@radar.local');
    fixture.destroy();
    fixture.nativeElement.remove();
  });

  it('el administrador sin cliente elegido solo ve las secciones globales y el selector de aplicación', async () => {
    sessionStorage.clear();
    const { fixture, el } = render('Admin', 'dev.admin@radar.local');
    const links = [...el.querySelectorAll('nav a')].map((a) => a.getAttribute('href'));

    expect(links).toContain('/clientes');
    expect(links).toContain('/integracion');
    expect(links[links.indexOf('/integracion') + 1]).toBe('/mapeo-de-tipos');
    expect(links).not.toContain('/buscar');
    expect(links).not.toContain('/busquedas');
    expect(links).not.toContain('/proveedores');
    expect(el.querySelector('.cred')).toBeNull();
    // The picker ships in its own chunk.
    await vi.waitFor(() => {
      fixture.detectChanges();
      if (!el.querySelector('app-client-picker')?.textContent?.includes('Elige una aplicación')) {
        throw new Error('picker not loaded yet');
      }
    });
    fixture.nativeElement.remove();
  });

  it('un cliente no ve el mapeo de tipos en la navegación', () => {
    const { fixture, el } = render('Client', 'dev.client@radar.local');
    const links = [...el.querySelectorAll('nav a')].map((a) => a.getAttribute('href'));

    expect(links).not.toContain('/mapeo-de-tipos');
    fixture.destroy();
    fixture.nativeElement.remove();
  });

  it('con cliente elegido muestra las secciones del cliente y la tarjeta de contexto', () => {
    sessionStorage.clear();
    const { fixture, el } = render('Admin', 'dev.admin@radar.local');
    TestBed.inject(TenantService).pick('radar-dev-local', 'demo-a');
    fixture.detectChanges();
    const links = [...el.querySelectorAll('nav a')].map((a) => a.getAttribute('href'));

    expect(links).toContain('/buscar');
    expect(links).toContain('/busquedas');
    expect(links).toContain('/tableros');
    // Notifications live in the bell popover; its «Ver todas» still opens /notificaciones.
    expect(links).not.toContain('/notificaciones');
    expect(el.querySelector('nav app-notification-badge')).toBeNull();
    expect(el.querySelector('.side-foot button.bell')).not.toBeNull();
    expect(el.querySelector('button.cred')?.getAttribute('aria-label')).toBe(
      'Contexto: A en radar-dev-local. Cambiar',
    );
    sessionStorage.clear();
    fixture.nativeElement.remove();
  });

  it('en pantallas pequeñas el menú abre un panel modal que se cierra con Escape y devuelve el foco', async () => {
    vi.stubGlobal('matchMedia', () => ({
      matches: true,
      addEventListener: vi.fn(),
      removeEventListener: vi.fn(),
    }));
    const { fixture, el } = render('Client', 'dev.client@radar.local');
    const menu = el.querySelector<HTMLButtonElement>('.topbar button')!;
    const side = el.querySelector<HTMLElement>('.side')!;
    // jsdom no aplica media queries: ahí ambos botones siguen con display: none y no aceptan el foco.
    const focusClose = vi.spyOn(el.querySelector<HTMLElement>('.drawer-close')!, 'focus');
    const focusMenu = vi.spyOn(menu, 'focus');

    expect(menu.getAttribute('aria-expanded')).toBe('false');
    expect(side.getAttribute('role')).toBeNull();
    menu.click();
    fixture.detectChanges();
    await new Promise((resolve) => setTimeout(resolve));

    expect(menu.getAttribute('aria-expanded')).toBe('true');
    expect(side.getAttribute('role')).toBe('dialog');
    expect(side.getAttribute('aria-modal')).toBe('true');
    expect(el.querySelector('main')!.hasAttribute('inert')).toBe(true);
    expect(el.querySelector('.scrim')).not.toBeNull();
    expect(focusClose).toHaveBeenCalled();
    expect(document.documentElement.style.overflow).toBe('hidden');

    side.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
    fixture.detectChanges();
    await new Promise((resolve) => setTimeout(resolve));

    expect(side.classList.contains('open')).toBe(false);
    expect(el.querySelector('main')!.hasAttribute('inert')).toBe(false);
    expect(el.querySelector('.scrim')).toBeNull();
    expect(focusMenu).toHaveBeenCalled();
    expect(document.documentElement.style.overflow).toBe('');
    fixture.nativeElement.remove();
  });

  it('en escritorio la barra se reduce a iconos con nombre accesible y recuerda la preferencia', () => {
    const first = render('Admin', 'dev.admin@radar.local');
    const toggle = first.el.querySelector<HTMLButtonElement>('.rail-toggle')!;

    expect(first.el.classList.contains('rail')).toBe(false);
    expect(toggle.getAttribute('aria-expanded')).toBe('true');
    toggle.click();
    first.fixture.detectChanges();

    expect(first.el.classList.contains('rail')).toBe(true);
    expect(toggle.getAttribute('aria-expanded')).toBe('false');
    expect(toggle.getAttribute('aria-label')).toBe('Expandir barra lateral');
    const link = first.el.querySelector<HTMLAnchorElement>('nav a[href="/clientes"]')!;
    expect(link.getAttribute('title')).toBe('Clientes y fuentes');
    expect(link.textContent).toContain('Clientes y fuentes');
    first.fixture.nativeElement.remove();

    TestBed.resetTestingModule();
    const again = render('Admin', 'dev.admin@radar.local');
    expect(again.el.classList.contains('rail')).toBe(true);
    again.fixture.nativeElement.remove();
  });

  it('en pantallas pequeñas la preferencia de barra reducida no aplica', () => {
    localStorage.setItem('radar.sidebar', 'collapsed');
    vi.stubGlobal('matchMedia', () => ({
      matches: true,
      addEventListener: vi.fn(),
      removeEventListener: vi.fn(),
    }));
    const { fixture, el } = render('Admin', 'dev.admin@radar.local');

    expect(el.classList.contains('rail')).toBe(false);
    expect(el.querySelector('nav a')!.hasAttribute('title')).toBe(false);
    fixture.nativeElement.remove();
  });

  it('con la barra reducida, la tarjeta de contexto abre el selector sin expandir la barra', async () => {
    sessionStorage.clear();
    localStorage.setItem('radar.sidebar', 'collapsed');
    const { fixture, el } = render('Admin', 'dev.admin@radar.local');
    TestBed.inject(TenantService).pick('radar-dev-local', 'demo-a');
    fixture.detectChanges();

    el.querySelector<HTMLButtonElement>('button.cred')!.click();
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();

    expect(el.classList.contains('rail')).toBe(true);
    expect(
      document.querySelector('[role="dialog"][aria-label="Cambiar de aplicación o cliente"]'),
    ).not.toBeNull();
    sessionStorage.clear();
    fixture.nativeElement.remove();
  });

  it('«Cerrar sesión», desde el menú de la cuenta, llama a logout', async () => {
    const { fixture, el, auth } = render('Client', 'dev.client@radar.local');
    const trigger = el.querySelector<HTMLButtonElement>('.me-btn')!;

    expect(trigger.getAttribute('aria-expanded')).toBe('false');
    trigger.click();
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();

    expect(trigger.getAttribute('aria-expanded')).toBe('true');
    const panel = document.querySelector<HTMLElement>('[role="dialog"][aria-label="Cuenta"]')!;
    expect(panel.textContent).toContain('a@ey.com');
    const button = [...panel.querySelectorAll('button')].find((b) =>
      b.textContent?.includes('Cerrar sesión'),
    )!;

    button.click();

    expect(auth.logout).toHaveBeenCalled();
    fixture.destroy();
    fixture.nativeElement.remove();
  });

  it('«Ayuda», desde el menú de la cuenta, abre el panel en su fragmento y pasa a los atajos', async () => {
    const { fixture, el } = render('Client', 'dev.client@radar.local');
    const settle = async () => {
      fixture.detectChanges();
      await fixture.whenStable();
      fixture.detectChanges();
    };
    el.querySelector<HTMLButtonElement>('.me-btn')!.click();
    await settle();
    const menu = document.querySelector<HTMLElement>('[role="dialog"][aria-label="Cuenta"]')!;
    [...menu.querySelectorAll('button')].find((b) => b.textContent?.trim() === 'Ayuda')!.click();
    await settle();

    const help = el.querySelector<HTMLElement>('[role="dialog"][aria-labelledby="ayuda-titulo"]')!;
    expect(help).not.toBeNull();
    expect(document.querySelector('[aria-label="Cuenta"]')).toBeNull();

    [...help.querySelectorAll('button')]
      .find((b) => b.textContent?.includes('Ver atajos de teclado'))!
      .click();
    await settle();
    await vi.waitFor(() => {
      if (!el.querySelector('app-shortcuts-dialog')) {
        throw new Error('shortcuts dialog not loaded yet');
      }
    });

    expect(el.querySelector('app-help-panel')).toBeNull();
    fixture.destroy();
    fixture.nativeElement.remove();
  });

  it('al cambiar de página el foco pasa al título; si solo cambian los parámetros no se mueve', async () => {
    const { fixture } = render('Client', 'dev.client@radar.local', [
      { code: 'radar-dev-local', name: 'Radar', tenants: [{ code: 'demo-a', name: 'A' }] },
    ]);
    const router = TestBed.inject(Router);
    router.resetConfig([{ path: '**', component: TitledPage }]);
    const settle = async () => {
      await fixture.whenStable();
      fixture.detectChanges();
      await new Promise((resolve) => setTimeout(resolve));
    };
    await router.navigateByUrl('/uno');
    await settle();
    await router.navigateByUrl('/dos');
    await settle();
    expect(document.activeElement?.tagName).toBe('H1');

    const drawerField = document.createElement('input');
    document.body.appendChild(drawerField);
    drawerField.focus();
    await router.navigateByUrl('/dos?agregar=radar-dev-local');
    await settle();
    expect(document.activeElement).toBe(drawerField);

    drawerField.remove();
    fixture.nativeElement.remove();
  });

  it('un enlace con ?cliente= abre ese cliente si el usuario tiene acceso, y si no lo ignora', async () => {
    const projects = [
      {
        code: 'radar-dev-local',
        name: 'Radar',
        tenants: [
          { code: 'demo-a', name: 'A' },
          { code: 'demo-b', name: 'B' },
        ],
      },
    ];
    const start = location.pathname + location.search;
    try {
      history.replaceState(null, '', '/monitoreo?corrida=r1&cliente=demo-b');
      const linked = render('Client', 'dev.client@radar.local', projects);
      await new Promise((resolve) => setTimeout(resolve));
      expect(TestBed.inject(TenantService).current()).toBe('demo-b');
      linked.fixture.nativeElement.remove();

      TestBed.resetTestingModule();
      localStorage.clear();
      history.replaceState(null, '', '/monitoreo?corrida=r1&cliente=ajeno');
      const foreign = render('Client', 'dev.client@radar.local', projects);
      await new Promise((resolve) => setTimeout(resolve));
      expect(TestBed.inject(TenantService).current()).toBe('demo-a');
      foreign.fixture.nativeElement.remove();
    } finally {
      history.replaceState(null, '', start);
    }
  });
});

describe('AppShell (Entra ID, contexto recordado)', () => {
  const projects = [
    { code: 'ihub-ai', name: 'iHub AI', tenants: [{ code: 'aenza', name: 'Aenza' }] },
  ];
  const settle = async (fixture: { detectChanges(): void }) => {
    await new Promise((resolve) => setTimeout(resolve));
    fixture.detectChanges();
  };

  const devAuth = environment.devAuth;

  beforeEach(() => {
    // Production has no development identity: projects only arrive from /me/projects.
    environment.devAuth = null;
    const storage = stubLocalStorage();
    storage.setItem('radar.context.remember', '1');
    storage.setItem('radar.project', 'ihub-ai');
    storage.setItem('radar.tenant', 'aenza');
  });

  afterEach(() => {
    environment.devAuth = devAuth;
    vi.unstubAllGlobals();
    sessionStorage.clear();
  });

  it('al recargar, el administrador ve la carga hasta que llegan sus proyectos, no «Sin clientes»', async () => {
    let resolve!: (value: ProjectOption[]) => void;
    const { fixture, el } = render('Admin', 'a@ey.com', [], {
      enabled: true,
      myProjects: () => new Promise<ProjectOption[]>((r) => (resolve = r)),
    });
    const main = el.querySelector('main')!;
    const card = el.querySelector<HTMLElement>('.cred')!;

    expect(main.textContent).toContain('Cargando tu información…');
    expect(main.textContent).not.toContain('todavía no tiene clientes');
    expect(card.textContent).not.toContain('Sin clientes');
    expect(card.getAttribute('aria-label')).toBe('Cargando contexto…');

    resolve(projects);
    await settle(fixture);

    expect(main.textContent).not.toContain('Cargando tu información…');
    expect(main.textContent).not.toContain('todavía no tiene clientes');
    expect(el.querySelector('.cred')?.getAttribute('aria-label')).toBe(
      'Contexto: Aenza en iHub AI. Cambiar',
    );
    fixture.nativeElement.remove();
  });

  it('en las páginas de administración no espera a los proyectos', async () => {
    const { fixture, el } = render('Admin', 'a@ey.com', [], {
      enabled: true,
      myProjects: () => new Promise<ProjectOption[]>(() => undefined),
    });
    const router = TestBed.inject(Router);
    router.resetConfig([{ path: '**', component: TitledPage }]);
    await router.navigateByUrl('/clientes');
    await settle(fixture);

    expect(el.querySelector('main h1')?.textContent).toBe('Página');
    expect(el.querySelector('main')!.textContent).not.toContain('Cargando tu información…');
    fixture.nativeElement.remove();
  });

  it('si fallan los proyectos muestra el error con «Reintentar» y no se queda cargando', async () => {
    const myProjects = vi
      .fn()
      .mockRejectedValueOnce(new Error('caída'))
      .mockResolvedValueOnce(projects);
    const { fixture, el } = render('Admin', 'a@ey.com', [], { enabled: true, myProjects });
    await settle(fixture);
    const main = el.querySelector('main')!;

    expect(main.textContent).not.toContain('Cargando tu información…');
    expect(main.textContent).not.toContain('todavía no tiene clientes');
    const retry = [...main.querySelectorAll('app-error-banner button')].find((b) =>
      b.textContent?.includes('Reintentar'),
    ) as HTMLButtonElement;
    retry.click();
    fixture.detectChanges();
    expect(main.textContent).toContain('Cargando tu información…');

    await settle(fixture);
    expect(myProjects).toHaveBeenCalledTimes(2);
    expect(main.querySelector('app-error-banner')).toBeNull();
    expect(TestBed.inject(TenantService).current()).toBe('aenza');
    fixture.nativeElement.remove();
  });
});
