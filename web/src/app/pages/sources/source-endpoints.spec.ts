import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ConfirmService } from '../../core/ui/confirm.service';
import { SourceEndpoints } from './source-endpoints';

const LIST = '/api/v1/sources/pe-sunat/endpoints';
const CHANGES = '/api/v1/sources/pe-sunat/endpoints/changes';
const ADMIN = '/api/v1/admin/sources';
const PUT = '/api/v1/admin/sources/pe-sunat/endpoints/nested.listUrl';

const ENDPOINT = {
  key: 'nested.listUrl',
  url: 'https://sunat.example/list?token=secret',
  isDefault: false,
  updatedAt: '2026-02-01T10:00:00Z',
  updatedBy: 'admin@example.com',
};
const HISTORY = {
  content: [
    {
      id: '1',
      sourceCode: 'pe-sunat',
      changedAt: '2026-02-01T10:00:00Z',
      changedBy: 'admin@example.com',
      key: 'nested.listUrl',
      oldValue: 'https://sunat.example/old',
      newValue: ENDPOINT.url,
      correlationId: null,
    },
  ],
  page: { number: 0, size: 10, totalElements: 1, totalPages: 1, first: true, last: true },
};

const tick = () => new Promise((resolve) => setTimeout(resolve));

async function render(canManage: boolean) {
  TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
  const controller = TestBed.inject(HttpTestingController);
  const fixture = TestBed.createComponent(SourceEndpoints);
  fixture.componentRef.setInput('code', 'pe-sunat');
  fixture.componentRef.setInput('canManage', canManage);
  fixture.detectChanges();
  await flushLoad(controller, canManage);
  fixture.detectChanges();
  return { fixture, controller, root: fixture.nativeElement as HTMLElement };
}

async function flushLoad(controller: HttpTestingController, canManage: boolean) {
  controller.expectOne(LIST).flush([ENDPOINT]);
  controller.expectOne((r) => r.url === CHANGES).flush(HISTORY);
  if (canManage) {
    controller.expectOne(ADMIN).flush([{ code: 'pe-sunat', version: 'abc123' }]);
  } else {
    controller.expectNone(ADMIN);
  }
  await tick();
}

describe('SourceEndpoints', () => {
  it('el administrador ve editar y restaurar junto a cada dirección', async () => {
    const { root } = await render(true);
    expect(root.textContent).toContain('nested.listUrl');
    expect(root.querySelector('[aria-label="Editar nested.listUrl"]')).not.toBeNull();
    expect(root.querySelector('[aria-label="Restaurar nested.listUrl"]')).not.toBeNull();
    expect(root.querySelector('ui-pager')).not.toBeNull();
  });

  it('el operador ve la lista y el historial sin acciones', async () => {
    const { root } = await render(false);
    expect(root.textContent).toContain('nested.listUrl');
    expect(root.textContent).toContain('admin@example.com');
    expect(root.querySelector('button[aria-label^="Editar"]')).toBeNull();
    expect(root.querySelector('button[aria-label^="Restaurar"]')).toBeNull();
  });

  it('un 404 muestra un mensaje claro', async () => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    const controller = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(SourceEndpoints);
    fixture.componentRef.setInput('code', 'pe-sunat');
    fixture.componentRef.setInput('canManage', false);
    fixture.detectChanges();
    controller
      .expectOne(LIST)
      .flush({ code: 'SOURCE_NOT_FOUND' }, { status: 404, statusText: 'Not Found' });
    controller.expectOne((r) => r.url === CHANGES).flush(HISTORY);
    await tick();
    fixture.detectChanges();
    expect((fixture.nativeElement as HTMLElement).textContent).toContain('La fuente no existe.');
  });

  it('editar abre el formulario en la misma dirección, con etiqueta, ayuda y foco en el campo', async () => {
    const { fixture, root } = await render(true);
    (root.querySelector('[aria-label="Editar nested.listUrl"]') as HTMLButtonElement).click();
    fixture.detectChanges();
    await fixture.whenStable();
    const input = root.querySelector('input[name="url"]') as HTMLInputElement;
    expect(input.closest('li')?.textContent).toContain('nested.listUrl');
    expect(input.closest('.field')).not.toBeNull();
    expect(root.querySelector(`label[for="${input.id}"]`)?.textContent).toContain('Dirección (URL)');
    expect(root.querySelector(`#${input.getAttribute('aria-describedby')}`)?.textContent).toContain(
      'sin usuario ni contraseña',
    );
    expect(document.activeElement).toBe(input);
    expect(root.textContent).toContain('Historial');
  });

  it('cancelar cierra el formulario y devuelve el foco a Editar', async () => {
    const { fixture, root } = await render(true);
    (root.querySelector('[aria-label="Editar nested.listUrl"]') as HTMLButtonElement).click();
    fixture.detectChanges();
    await fixture.whenStable();
    const cancel = [...root.querySelectorAll('form button')].find(
      (b) => b.textContent?.trim() === 'Cancelar',
    ) as HTMLButtonElement;
    cancel.click();
    fixture.detectChanges();
    await fixture.whenStable();
    expect(root.querySelector('input[name="url"]')).toBeNull();
    expect(document.activeElement).toBe(root.querySelector('[aria-label="Editar nested.listUrl"]'));
  });

  it('un error de validación muestra su mensaje y conserva el formulario', async () => {
    const { fixture, controller, root } = await render(true);
    (root.querySelector('[aria-label="Editar nested.listUrl"]') as HTMLButtonElement).click();
    fixture.detectChanges();
    const input = root.querySelector('input[name="url"]') as HTMLInputElement;
    input.value = 'http://127.0.0.1/x';
    input.dispatchEvent(new Event('input'));
    (root.querySelector('form') as HTMLFormElement).dispatchEvent(new Event('submit'));
    const put = controller.expectOne(PUT);
    expect(put.request.method).toBe('PUT');
    expect(put.request.headers.get('If-Match')).toBe('"abc123"');
    put.flush(
      { code: 'INVALID_FIELD', detail: 'The address must use https.' },
      { status: 400, statusText: 'Bad Request' },
    );
    await tick();
    fixture.detectChanges();
    expect(root.querySelector('[role="alert"]')?.textContent).toContain(
      'Los datos enviados no son válidos.',
    );
    expect(root.querySelector('input[name="url"]')).not.toBeNull();
  });

  it('un 412 recarga la lista y avisa de que otra persona la cambió', async () => {
    const { fixture, controller, root } = await render(true);
    (root.querySelector('[aria-label="Editar nested.listUrl"]') as HTMLButtonElement).click();
    fixture.detectChanges();
    (root.querySelector('form') as HTMLFormElement).dispatchEvent(new Event('submit'));
    controller
      .expectOne(PUT)
      .flush({ code: 'PRECONDITION_FAILED' }, { status: 412, statusText: 'Precondition Failed' });
    await tick();
    await flushLoad(controller, true);
    fixture.detectChanges();
    expect(root.querySelector('[role="status"], [role="alert"]')?.textContent).toContain(
      'Otra persona cambió',
    );
    expect(root.querySelector('input[name="url"]')).toBeNull();
  });

  it('restaurar pide confirmación y no se llama si se cancela', async () => {
    const { fixture, controller, root } = await render(true);
    const confirm = TestBed.inject(ConfirmService);
    (root.querySelector('[aria-label="Restaurar nested.listUrl"]') as HTMLButtonElement).click();
    expect(confirm.pending()).not.toBeNull();
    confirm.answer(false);
    await tick();
    fixture.detectChanges();
    controller.expectNone(PUT);
  });
});
