import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { stubLocalStorage } from '../../../testing/storage';
import { ConfirmService } from '../../core/ui/confirm.service';
import { TenantsPage } from './tenants-page';

describe('TenantsPage', () => {
  let controller: HttpTestingController;
  const ask = vi.fn();

  beforeEach(() => {
    stubLocalStorage();
    ask.mockReset().mockResolvedValue(true);
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideRouter([]),
        { provide: ConfirmService, useValue: { ask } },
      ],
    });
    controller = TestBed.inject(HttpTestingController);
  });

  afterEach(() => vi.unstubAllGlobals());

  const aenza = {
    id: '1',
    code: 'aenza',
    name: 'Aenza',
    isActive: true,
    applications: ['ihub-ai'],
  };
  const copeinca = {
    id: '2',
    code: 'copeinca',
    name: 'Copeinca',
    isActive: true,
    applications: [],
  };
  const application = (sources: string[]) => ({
    id: 'a',
    code: 'ihub-ai',
    name: 'iHub AI',
    isActive: true,
    tenants: [{ code: 'aenza', name: 'Aenza', isActive: true, sources }],
  });
  const sources = ['OFAC', 'ONU', 'AM'].map((code) => ({
    code,
    name: code,
    description: '',
    country: 'INT',
    category: 'Sanctions',
    isActive: true,
  }));

  const settle = async (fixture: { detectChanges(): void }) => {
    await new Promise((resolve) => setTimeout(resolve));
    fixture.detectChanges();
  };

  const flushLoad = async (fixture: { detectChanges(): void }, apps = [application(['OFAC'])]) => {
    controller
      .expectOne((r) => r.url === '/api/v1/admin/tenants')
      .flush({ content: [aenza, copeinca] });
    controller.expectOne((r) => r.url === '/api/v1/admin/applications').flush({ content: apps });
    // El endpoint de fuentes responde una lista simple, no una página.
    controller.expectOne((r) => r.url === '/api/v1/admin/sources').flush(sources);
    await settle(fixture);
    fixture.detectChanges();
  };

  const open = async () => {
    const fixture = TestBed.createComponent(TenantsPage);
    fixture.detectChanges();
    await flushLoad(fixture);
    return { fixture, root: fixture.nativeElement as HTMLElement };
  };

  const button = (root: HTMLElement, text: string) =>
    Array.from(root.querySelectorAll('button')).find((b) =>
      b.textContent?.includes(text),
    ) as HTMLButtonElement;

  it('muestra los proyectos con sus clientes y guarda las fuentes por proyecto y cliente', async () => {
    const { fixture, root } = await open();
    expect(root.querySelector('.project-node')?.textContent).toContain('iHub AI');

    (root.querySelector('.client-node') as HTMLButtonElement).click();
    fixture.detectChanges();
    const save = button(root, 'Guardar');
    expect(save.disabled).toBe(true);

    (root.querySelector('.picker-trigger') as HTMLButtonElement).click();
    fixture.detectChanges();
    const boxes = Array.from(
      root.querySelectorAll('.picker-row input[type=checkbox]'),
    ) as HTMLInputElement[];
    expect(boxes.map((box) => box.checked)).toEqual([true, false, false]);
    boxes[1].click();
    fixture.detectChanges();
    expect(save.disabled).toBe(false);
    save.click();

    const put = controller.expectOne('/api/v1/admin/applications/ihub-ai/tenants/aenza/sources');
    expect(put.request.body).toEqual({ sources: ['OFAC', 'ONU'] });
    put.flush(application(['OFAC', 'ONU']));
    await settle(fixture);
    await flushLoad(fixture, [application(['OFAC', 'ONU'])]);
  });

  it('agrega un cliente nuevo al proyecto: lo crea y lo vincula', async () => {
    const { fixture, root } = await open();
    button(root, 'Nuevo cliente').click();
    fixture.detectChanges();
    await settle(fixture);

    const name = root.querySelector('#client-name') as HTMLInputElement;
    const code = root.querySelector('#client-code') as HTMLInputElement;
    name.value = 'Centenario';
    name.dispatchEvent(new Event('input'));
    code.value = 'centenario';
    code.dispatchEvent(new Event('input'));
    fixture.detectChanges();
    button(root, 'Agregar cliente').click();

    const create = controller.expectOne('/api/v1/admin/tenants');
    expect(create.request.body).toEqual({ code: 'centenario', name: 'Centenario' });
    create.flush({ ...aenza, code: 'centenario', name: 'Centenario', applications: [] });
    await settle(fixture);

    const link = controller.expectOne('/api/v1/admin/applications/ihub-ai/tenants');
    expect(link.request.body).toEqual({ tenants: ['aenza', 'centenario'] });
    link.flush(application(['OFAC']));
    await settle(fixture);
    await flushLoad(fixture);
  });

  it('con ?agregar= (desde el selector de contexto) abre el alta de cliente en esa aplicación', async () => {
    const router = TestBed.inject(Router);
    await router.navigateByUrl('/?agregar=ihub-ai');
    const { fixture, root } = await open();
    await settle(fixture);

    expect(router.url).toBe('/');
    expect((root.querySelector('#client-app') as HTMLSelectElement).value).toBe('ihub-ai');
    expect(root.querySelector('#client-name')).not.toBeNull();
  });

  it('agrupa los clientes bajo su proyecto, sin repetir el proyecto en cada fila', async () => {
    const { root } = await open();
    const headers = Array.from(root.querySelectorAll('thead th')).map((th) => th.textContent?.trim());
    expect(headers).toEqual(['Cliente', 'Código', 'Estado', 'Fuentes']);
    const group = root.querySelector('tr.group')!;
    expect(group.textContent).toContain('iHub AI');
    expect(group.textContent).toContain('ihub-ai');
    expect(group.textContent).toContain('1 cliente');
    expect(root.querySelectorAll('tbody tr:not(.group)')).toHaveLength(1);
  });

  it('pliega y despliega un proyecto con un botón aria-expanded', async () => {
    const { fixture, root } = await open();
    const toggle = root.querySelector('.toggle') as HTMLButtonElement;
    const clients = root.querySelector(`#${toggle.getAttribute('aria-controls')}`) as HTMLElement;
    expect(toggle.getAttribute('aria-expanded')).toBe('true');
    expect(clients.hidden).toBe(false);

    toggle.click();
    fixture.detectChanges();
    expect(toggle.getAttribute('aria-expanded')).toBe('false');
    expect(clients.hidden).toBe(true);

    toggle.click();
    fixture.detectChanges();
    expect(clients.hidden).toBe(false);
  });

  it('la cabecera del proyecto lleva «Claves de API» (enlace con ?claves=) y «Editar»', async () => {
    const { fixture, root } = await open();
    const keys = root.querySelector('tr.group a') as HTMLAnchorElement;
    expect(keys.textContent).toContain('Claves de API');
    expect(keys.getAttribute('href')).toBe('/aplicaciones?claves=ihub-ai');

    button(root, 'Editar').click();
    fixture.detectChanges();
    await settle(fixture);
    expect((root.querySelector('#app-name') as HTMLInputElement).value).toBe('iHub AI');
  });

  it('un proyecto sin clientes ofrece «Agregar cliente» dentro de su grupo', async () => {
    const fixture = TestBed.createComponent(TenantsPage);
    fixture.detectChanges();
    await flushLoad(fixture, [{ ...application([]), tenants: [] }]);
    const root = fixture.nativeElement as HTMLElement;
    const empty = root.querySelector('tbody:not(:has(.group)) tr')!;
    expect(empty.textContent).toContain('Sin clientes');

    (empty.querySelector('button') as HTMLButtonElement).click();
    fixture.detectChanges();
    await settle(fixture);
    expect((root.querySelector('#client-app') as HTMLSelectElement).value).toBe('ihub-ai');
  });

  it('el filtro de proyecto está visible, sin abrir «Filtros»', async () => {
    const fixture = TestBed.createComponent(TenantsPage);
    fixture.detectChanges();
    const second = { ...application([]), id: 'b', code: 'spots', name: 'Spots', tenants: [] };
    await flushLoad(fixture, [application(['OFAC']), second]);
    const root = fixture.nativeElement as HTMLElement;
    expect(Array.from(root.querySelectorAll('button')).some((b) => b.textContent?.includes('Filtros'))).toBe(false);
    expect(root.querySelectorAll('tr.group')).toHaveLength(2);

    const filter = root.querySelector('#tenant-app') as HTMLSelectElement;
    filter.value = 'spots';
    filter.dispatchEvent(new Event('change'));
    fixture.detectChanges();
    expect(root.querySelectorAll('tr.group')).toHaveLength(1);

    button(root, 'Nuevo cliente').click();
    fixture.detectChanges();
    await settle(fixture);
    expect((root.querySelector('#client-app') as HTMLSelectElement).value).toBe('spots');
  });
  it('ofrece todas las aplicaciones activas del maestro, incluso las que ya tienen clientes', async () => {
    const fixture = TestBed.createComponent(TenantsPage);
    fixture.detectChanges();
    const second = {
      ...application([]),
      id: 'b',
      code: 'integrity-plus',
      name: 'Integrity+',
      tenants: [],
    };
    const off = {
      ...application([]),
      id: 'c',
      code: 'old',
      name: 'Vieja',
      isActive: false,
      tenants: [],
    };
    await flushLoad(fixture, [application(['OFAC']), second, off]);
    const root = fixture.nativeElement as HTMLElement;
    button(root, 'Nuevo cliente').click();
    fixture.detectChanges();
    await settle(fixture);

    const select = root.querySelector('#client-app') as HTMLSelectElement;
    expect(Array.from(select.options).map((o) => [o.value, o.disabled])).toEqual([
      ['', false],
      ['ihub-ai', false],
      ['integrity-plus', false],
    ]);
    select.value = 'integrity-plus';
    select.dispatchEvent(new Event('change'));
    fixture.detectChanges();
    const name = root.querySelector('#client-name') as HTMLInputElement;
    name.value = 'Centenario Perú';
    name.dispatchEvent(new Event('input'));
    fixture.detectChanges();
    await settle(fixture);
    expect((root.querySelector('#client-code') as HTMLInputElement).value).toBe('centenario-peru');
    // El grupo vacío también tiene «Agregar cliente»: el del formulario es el último.
    Array.from(root.querySelectorAll('button'))
      .filter((b) => b.textContent?.includes('Agregar cliente'))
      .at(-1)!
      .click();

    const create = controller.expectOne('/api/v1/admin/tenants');
    expect(create.request.body).toEqual({ code: 'centenario-peru', name: 'Centenario Perú' });
    create.flush({ ...aenza, code: 'centenario-peru', applications: [] });
    await settle(fixture);
    const link = controller.expectOne('/api/v1/admin/applications/integrity-plus/tenants');
    expect(link.request.body).toEqual({ tenants: ['centenario-peru'] });
    link.flush(second);
    await settle(fixture);
    await flushLoad(fixture);
  });
  it('quita al cliente del proyecto', async () => {
    const { fixture, root } = await open();
    (root.querySelector('.client-node') as HTMLButtonElement).click();
    fixture.detectChanges();
    button(root, 'Quitar de este proyecto').click();
    await settle(fixture);
    expect(ask).toHaveBeenCalledOnce();

    const link = controller.expectOne('/api/v1/admin/applications/ihub-ai/tenants');
    expect(link.request.body).toEqual({ tenants: [] });
    link.flush({ ...application([]), tenants: [] });
    await settle(fixture);
    await flushLoad(fixture, [{ ...application([]), tenants: [] }]);
  });

  it('no quita al cliente si se cancela la confirmación', async () => {
    ask.mockResolvedValue(false);
    const { fixture, root } = await open();
    (root.querySelector('.client-node') as HTMLButtonElement).click();
    fixture.detectChanges();
    button(root, 'Quitar de este proyecto').click();
    await settle(fixture);

    controller.expectNone('/api/v1/admin/applications/ihub-ai/tenants');
  });
});
