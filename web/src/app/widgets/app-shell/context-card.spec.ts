import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { AuthService } from '../../core/auth/auth.service';
import { type ProjectOption, TenantService } from '../../core/tenant/tenant.service';
import { stubLocalStorage } from '../../../testing/storage';
import { ContextCard } from './context-card';

const projects = [
  {
    code: 'ihub-ai',
    name: 'iHub AI',
    tenants: [
      { code: 'aenza', name: 'Aenza' },
      { code: 'copeinca', name: 'Copeinca' },
    ],
  },
  { code: 'spots', name: 'Spots', tenants: [{ code: 'aenza', name: 'Aenza' }] },
];

async function render(role: 'admin' | 'client', options: ProjectOption[] = projects) {
  TestBed.configureTestingModule({
    providers: [
      provideRouter([]),
      provideHttpClient(),
      provideHttpClientTesting(),
      {
        provide: AuthService,
        useValue: {
          me: signal({ role, displayName: 'Ana', email: 'a@ey.com', roles: [] }),
          isAdmin: () => role === 'admin',
          isClient: () => role === 'client',
        },
      },
    ],
  });
  TestBed.inject(TenantService).setProjects(options);
  TestBed.inject(TenantService).pick('ihub-ai', 'aenza');
  const fixture = TestBed.createComponent(ContextCard);
  document.body.appendChild(fixture.nativeElement);
  fixture.detectChanges();
  const root = fixture.nativeElement as HTMLElement;
  return { fixture, root };
}

async function open(fixture: Awaited<ReturnType<typeof render>>['fixture']) {
  (fixture.nativeElement as HTMLElement).querySelector<HTMLButtonElement>('button.cred')!.click();
  fixture.detectChanges();
  await fixture.whenStable();
  fixture.detectChanges();
  return document.querySelector<HTMLElement>('[role="dialog"]')!;
}

const key = (target: HTMLElement, k: string) =>
  target.dispatchEvent(new KeyboardEvent('keydown', { key: k, bubbles: true, cancelable: true }));

describe('ContextCard', () => {
  beforeEach(() => stubLocalStorage());

  afterEach(() => {
    vi.unstubAllGlobals();
    document.body.querySelectorAll('app-context-card').forEach((n) => n.remove());
  });

  it('el administrador ve aplicaciones y clientes, y siempre puede agregar un cliente', async () => {
    const { fixture, root } = await render('admin');
    expect(root.querySelector('.cred')?.getAttribute('aria-label')).toBe(
      'Contexto: Aenza en iHub AI. Cambiar',
    );

    const panel = await open(fixture);
    expect(panel.getAttribute('aria-label')).toBe('Cambiar de aplicación o cliente');
    expect(panel.querySelectorAll('.app-list [role="option"]')).toHaveLength(2);
    const add = panel.querySelector<HTMLAnchorElement>('a.ctx-add')!;
    expect(add.getAttribute('aria-label')).toBe('Agregar cliente a iHub AI');
    expect(add.getAttribute('href')).toBe('/clientes?agregar=ihub-ai');
    fixture.destroy();
  });

  it('con el teclado se elige otro cliente y se anuncia el cambio', async () => {
    const { fixture } = await render('admin');
    const switched = vi.fn();
    fixture.componentInstance.switched.subscribe(switched);
    const panel = await open(fixture);
    const input = panel.querySelector<HTMLInputElement>('input')!;
    expect(document.activeElement).toBe(input);

    key(input, 'ArrowDown');
    key(input, 'Enter');
    await fixture.whenStable();
    fixture.detectChanges();

    expect(TestBed.inject(TenantService).current()).toBe('copeinca');
    expect(switched).toHaveBeenCalledWith('Ahora trabajas para Copeinca en iHub AI');
    expect(document.querySelector('[role="dialog"]')).toBeNull();
    fixture.destroy();
  });

  it('Escape primero limpia la búsqueda y después cierra', async () => {
    const { fixture } = await render('admin');
    const panel = await open(fixture);
    const input = panel.querySelector<HTMLInputElement>('input')!;
    input.value = 'cope';
    input.dispatchEvent(new Event('input'));
    fixture.detectChanges();
    expect(panel.querySelector('mark')?.textContent).toBe('Cope');

    key(input, 'Escape');
    fixture.detectChanges();
    expect(input.value).toBe('');
    expect(document.querySelector('[role="dialog"]')).not.toBeNull();

    key(input, 'Escape');
    fixture.detectChanges();
    expect(document.querySelector('[role="dialog"]')).toBeNull();
    fixture.destroy();
  });

  it('la tarjeta y el selector usan el color de la aplicación y el logo del cliente', async () => {
    URL.createObjectURL = () => 'blob:aenza';
    const branded = [
      {
        ...projects[0],
        color: 'plum',
        tenants: [{ code: 'aenza', name: 'Aenza', logoVersion: 'v1' }],
      },
      projects[1],
    ];
    const { fixture, root } = await render('admin', branded);
    TestBed.inject(HttpTestingController)
      .expectOne('/api/v1/me/tenants/aenza/logo')
      .flush(new Blob(['png']));
    await new Promise((resolve) => setTimeout(resolve));
    fixture.detectChanges();

    expect(root.querySelector<HTMLElement>('.cred')!.style.getPropertyValue('--cover')).toBe(
      'var(--cover-plum)',
    );
    expect(root.querySelector('.cred-seal img')?.getAttribute('src')).toBe('blob:aenza');

    const panel = await open(fixture);
    const option = panel.querySelector<HTMLElement>('.app-list [role="option"] .swatch')!;
    expect(option.style.getPropertyValue('--cover')).toBe('var(--cover-plum)');
    expect(panel.querySelector('ui-seal img')?.getAttribute('src')).toBe('blob:aenza');
    fixture.destroy();
  });

  it('el cliente ve una lista simple, sin códigos ni opciones de administración', async () => {
    const { fixture, root } = await render('client');
    expect(root.querySelector('.cred')?.getAttribute('aria-label')).toBe('Cliente: Aenza. Cambiar');

    const panel = await open(fixture);
    expect(panel.getAttribute('aria-label')).toBe('Cambiar de cliente');
    expect(panel.querySelector('.app-list, .ctx-add, code')).toBeNull();
    expect(panel.textContent).not.toContain('Administrar clientes');
    fixture.destroy();
  });

  it('el cliente con un solo cliente ve la tarjeta fija, sin selector', async () => {
    const { fixture, root } = await render('client', [{ ...projects[1], code: 'ihub-ai' }]);
    expect(root.querySelector('button.cred')).toBeNull();
    expect(root.querySelector('.cred.static')?.textContent).toContain('Aenza');
    fixture.destroy();
  });
});
