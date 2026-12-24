import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { stubLocalStorage } from '../../../testing/storage';
import { ApplicationsPage } from './applications-page';

describe('ApplicationsPage', () => {
  let controller: HttpTestingController;

  beforeEach(() => {
    stubLocalStorage();
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])] });
    controller = TestBed.inject(HttpTestingController);
  });

  afterEach(() => vi.unstubAllGlobals());

  const app = (code: string, name: string, isActive = true) => ({
    id: code,
    code,
    name,
    description: `Descripción de ${name}`,
    isActive,
    tenants: [],
  });

  const settle = async (fixture: { detectChanges(): void }) => {
    await new Promise((resolve) => setTimeout(resolve));
    fixture.detectChanges();
  };

  const open = async () => {
    const fixture = TestBed.createComponent(ApplicationsPage);
    fixture.detectChanges();
    controller
      .expectOne((r) => r.url === '/api/v1/admin/applications')
      .flush({ content: [app('ihub-ai', 'Forensic Hub'), app('integrity-plus', 'Integrity+', false)] });
    await settle(fixture);
    return { fixture, root: fixture.nativeElement as HTMLElement };
  };

  const button = (root: HTMLElement, text: string) =>
    Array.from(root.querySelectorAll('button')).find((b) => b.textContent?.includes(text)) as HTMLButtonElement;

  const radio = (root: HTMLElement, text: string) =>
    Array.from(root.querySelectorAll('label.color'))
      .find((l) => l.textContent?.includes(text))!
      .querySelector('input') as HTMLInputElement;

  it('lista el maestro con código, nombre, descripción y estado', async () => {
    const { root } = await open();
    const rows = Array.from(root.querySelectorAll('tbody tr')).map((r) => r.textContent);
    expect(rows).toHaveLength(2);
    expect(rows[0]).toContain('ihub-ai');
    expect(rows[0]).toContain('Forensic Hub');
    expect(rows[0]).toContain('Descripción de Forensic Hub');
    expect(rows[1]).toContain('Inactiva');
  });

  it('el nombre abre la edición y la acción de claves lleva nombre y ayuda propios', async () => {
    const { fixture, root } = await open();
    const keys = root.querySelector('button[aria-label="Claves de API de Forensic Hub"]')!;
    expect(keys.getAttribute('title')).toBe('Claves de API');
    expect(root.querySelector('button[aria-label^="Ver"]')).toBeNull();

    (root.querySelector('tbody .cell-link') as HTMLButtonElement).click();
    fixture.detectChanges();
    await settle(fixture);
    expect(root.querySelector('#app-name')).not.toBeNull();
  });

  it('con ?claves= abre el panel de claves de esa aplicación y limpia la URL', async () => {
    const router = TestBed.inject(Router);
    await router.navigateByUrl('/?claves=ihub-ai');
    const { fixture, root } = await open();
    controller.expectOne('/api/v1/admin/applications/ihub-ai/api-keys').flush([]);
    await settle(fixture);
    expect(root.querySelector('app-application-api-keys')).not.toBeNull();
    expect(root.textContent).toContain('Claves de API · Forensic Hub');
    expect(router.url).toBe('/');
  });

  it('crea una aplicación nueva con su descripción', async () => {
    const { fixture, root } = await open();
    button(root, 'Nueva aplicación').click();
    fixture.detectChanges();
    await settle(fixture);
    const fill = (selector: string, value: string) => {
      const input = root.querySelector(selector) as HTMLInputElement;
      input.value = value;
      input.dispatchEvent(new Event('input'));
    };
    fill('#app-name', 'Spots');
    fill('#app-code', 'spots');
    fill('#app-description', 'App de spots');
    fixture.detectChanges();
    const plum = radio(root, 'Ciruela');
    expect(plum.closest('label')?.textContent).toContain('Ciruela');
    plum.click();
    fixture.detectChanges();
    button(root, 'Guardar').click();

    const create = controller.expectOne('/api/v1/admin/applications');
    expect(create.request.method).toBe('POST');
    expect(create.request.body).toEqual({
      code: 'spots',
      name: 'Spots',
      description: 'App de spots',
      color: 'plum',
    });
    create.flush(app('spots', 'Spots'));
    await settle(fixture);
    controller.expectOne((r) => r.url === '/api/v1/admin/applications').flush({ content: [] });
  });

  it('al editar, «Automático» quita el color elegido', async () => {
    const fixture = TestBed.createComponent(ApplicationsPage);
    fixture.detectChanges();
    controller
      .expectOne((r) => r.url === '/api/v1/admin/applications')
      .flush({ content: [{ ...app('ihub-ai', 'Forensic Hub'), color: 'teal' }] });
    await settle(fixture);
    const root = fixture.nativeElement as HTMLElement;
    expect(
      root.querySelector<HTMLElement>('tbody .swatch')!.style.getPropertyValue('--cover'),
    ).toBe('var(--cover-teal)');
    root.querySelector<HTMLElement>('[aria-label="Editar Forensic Hub"]')!.click();
    fixture.detectChanges();
    await settle(fixture);
    expect(radio(root, 'Petróleo').checked).toBe(true);
    radio(root, 'Automático').click();
    fixture.detectChanges();
    button(root, 'Guardar').click();

    const patch = controller.expectOne('/api/v1/admin/applications/ihub-ai');
    expect(patch.request.body).toEqual({
      name: 'Forensic Hub',
      description: 'Descripción de Forensic Hub',
      color: null,
    });
    patch.flush(app('ihub-ai', 'Forensic Hub'));
    await settle(fixture);
    controller.expectOne((r) => r.url === '/api/v1/admin/applications').flush({ content: [] });
  });

  it('desactiva una aplicación al mover el switch, sin confirmación', async () => {
    const { fixture, root } = await open();
    (root.querySelector('tbody tr input[role=switch], tbody tr button[role=switch]') as HTMLElement).click();
    fixture.detectChanges();

    const patch = controller.expectOne('/api/v1/admin/applications/ihub-ai');
    expect(patch.request.method).toBe('PATCH');
    expect(patch.request.body).toEqual({ isActive: false });
    patch.flush(app('ihub-ai', 'Forensic Hub', false));
    await settle(fixture);
    controller.expectOne((r) => r.url === '/api/v1/admin/applications').flush({ content: [] });
  });
});
