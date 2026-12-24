import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { stubLocalStorage } from '../../../testing/storage';
import { ConfirmService } from '../../core/ui/confirm.service';
import { SubjectTypeAliasesPage, normalizeAlias } from './subject-type-aliases-page';

const URL = '/api/v1/admin/subject-type-aliases';

describe('SubjectTypeAliasesPage', () => {
  let controller: HttpTestingController;

  beforeEach(() => {
    stubLocalStorage();
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    controller = TestBed.inject(HttpTestingController);
  });

  afterEach(() => vi.unstubAllGlobals());

  const alias = (id: string, text: string, type: 'Company' | 'Person') => ({
    id,
    alias: text,
    normalizedAlias: normalizeAlias(text),
    type,
    createdAt: '2027-01-02T10:00:00Z',
    updatedAt: '2027-01-02T10:00:00Z',
  });

  const settle = async (fixture: { detectChanges(): void }) => {
    await new Promise((resolve) => setTimeout(resolve));
    fixture.detectChanges();
  };

  const open = async (
    content = [alias('1', 'Persona Natural', 'Person'), alias('2', 'Persona Jurídica', 'Company')],
  ) => {
    const fixture = TestBed.createComponent(SubjectTypeAliasesPage);
    fixture.detectChanges();
    controller.expectOne((r) => r.url === URL).flush({ content, page: { hasNext: false } });
    await settle(fixture);
    return { fixture, root: fixture.nativeElement as HTMLElement };
  };

  const button = (root: HTMLElement, text: string) =>
    Array.from(root.querySelectorAll('button')).find((b) =>
      b.textContent?.includes(text),
    ) as HTMLButtonElement;

  const fill = (root: HTMLElement, selector: string, value: string) => {
    const field = root.querySelector(selector) as HTMLInputElement | HTMLSelectElement;
    field.value = value;
    field.dispatchEvent(new Event(field instanceof HTMLSelectElement ? 'change' : 'input'));
  };

  const fillForm = async (
    fixture: { detectChanges(): void },
    root: HTMLElement,
    text: string,
    type: string,
  ) => {
    fill(root, '#alias-value', text);
    fill(root, '#alias-type', type);
    fixture.detectChanges();
    await settle(fixture);
  };

  it('normaliza como la API: sin tildes, sin mayúsculas, solo letras y números', () => {
    for (const value of [
      'Persona Jurídica',
      'PERSONA_JURIDICA',
      'Persona-Jurídica',
      'personajuridica',
    ]) {
      expect(normalizeAlias(value)).toBe('personajuridica');
    }
  });

  it('lista los alias con su tipo en español', async () => {
    const { root } = await open();
    const rows = Array.from(root.querySelectorAll('tbody tr')).map((r) => r.textContent);
    expect(rows).toHaveLength(2);
    expect(rows[0]).toContain('Persona Jurídica');
    expect(rows[0]).toContain('Empresa');
    expect(rows[1]).toContain('Persona natural');
    expect(root.querySelector('ui-pager')).not.toBeNull();
    expect(root.textContent).toContain('"type": "Persona Natural"');
  });

  it('sin alias muestra el estado vacío con la acción para agregar el primero', async () => {
    const { fixture, root } = await open([]);
    expect(root.querySelector('table')).toBeNull();
    expect(root.textContent).toContain('Aún no hay alias');
    button(root, 'Agregar el primer alias').click();
    fixture.detectChanges();
    await settle(fixture);
    expect(root.querySelector('#alias-value')).not.toBeNull();
  });

  it('filtra por tipo', async () => {
    const { fixture, root } = await open();
    fill(root, '#alias-filter', 'Company');
    fixture.detectChanges();
    const rows = Array.from(root.querySelectorAll('tbody tr')).map((r) => r.textContent);
    expect(rows).toHaveLength(1);
    expect(rows[0]).toContain('Persona Jurídica');
  });

  it('crea un alias y muestra cómo se normaliza', async () => {
    const { fixture, root } = await open();
    button(root, 'Agregar alias').click();
    fixture.detectChanges();
    await settle(fixture);
    await fillForm(fixture, root, 'Persona-Natural 2', 'Person');
    expect(root.querySelector('#alias-hint')?.textContent).toContain('«personanatural2»');
    button(root, 'Guardar').click();

    const create = controller.expectOne(URL);
    expect(create.request.method).toBe('POST');
    expect(create.request.body).toEqual({ alias: 'Persona-Natural 2', type: 'Person' });
    create.flush(alias('3', 'Persona-Natural 2', 'Person'), { status: 201, statusText: 'Created' });
    await settle(fixture);
    controller.expectOne((r) => r.url === URL).flush({ content: [], page: { hasNext: false } });
  });

  it('bloquea «Company» y «Person» antes de enviar', async () => {
    const { fixture, root } = await open();
    button(root, 'Agregar alias').click();
    fixture.detectChanges();
    await settle(fixture);
    await fillForm(fixture, root, 'PERSON', 'Person');
    expect(root.querySelector('#alias-hint')?.textContent).toContain('ya acepta');
    expect(button(root, 'Guardar').disabled).toBe(true);
  });

  it('el 409 nombra el alias que ya cubre ese valor', async () => {
    const { fixture, root } = await open();
    button(root, 'Agregar alias').click();
    fixture.detectChanges();
    await settle(fixture);
    await fillForm(fixture, root, 'persona_juridica', 'Person');
    button(root, 'Guardar').click();
    controller
      .expectOne(URL)
      .flush(
        { code: 'SUBJECT_TYPE_ALIAS_EXISTS', detail: 'Alias already covered by Persona Jurídica.' },
        { status: 409, statusText: 'Conflict' },
      );
    await settle(fixture);
    const message = root.querySelector('[role=alert]')!.textContent!;
    expect(message).toContain('«Persona Jurídica»');
    expect(message).toContain('Empresa');
    expect(root.querySelector('#alias-value')).not.toBeNull();
  });

  it('el 400 explica qué alias son válidos', async () => {
    const { fixture, root } = await open();
    button(root, 'Agregar alias').click();
    fixture.detectChanges();
    await settle(fixture);
    await fillForm(fixture, root, 'Natural', 'Person');
    button(root, 'Guardar').click();
    controller
      .expectOne(URL)
      .flush(
        { code: 'SUBJECT_TYPE_ALIAS_INVALID', detail: 'Invalid.' },
        { status: 400, statusText: 'Bad Request' },
      );
    await settle(fixture);
    expect(root.querySelector('[role=alert]')!.textContent).toContain('El alias no es válido');
  });

  it('edita un alias con PUT', async () => {
    const { fixture, root } = await open();
    root.querySelector<HTMLElement>('[aria-label="Editar Persona Natural"]')!.click();
    fixture.detectChanges();
    await settle(fixture);
    expect((root.querySelector('#alias-value') as HTMLInputElement).value).toBe('Persona Natural');
    await fillForm(fixture, root, 'Natural', 'Person');
    button(root, 'Guardar').click();

    const put = controller.expectOne(`${URL}/1`);
    expect(put.request.method).toBe('PUT');
    expect(put.request.body).toEqual({ alias: 'Natural', type: 'Person' });
    put.flush(alias('1', 'Natural', 'Person'));
    await settle(fixture);
    controller.expectOne((r) => r.url === URL).flush({ content: [], page: { hasNext: false } });
  });

  it('elimina solo si se confirma', async () => {
    const { fixture, root } = await open();
    const ask = vi.spyOn(TestBed.inject(ConfirmService), 'ask').mockResolvedValueOnce(false);
    root.querySelector<HTMLElement>('[aria-label="Eliminar Persona Natural"]')!.click();
    await settle(fixture);
    controller.expectNone(`${URL}/1`);
    expect(ask.mock.calls[0][0].message).toContain('Persona Natural');

    ask.mockResolvedValueOnce(true);
    root.querySelector<HTMLElement>('[aria-label="Eliminar Persona Natural"]')!.click();
    await settle(fixture);
    const del = controller.expectOne(`${URL}/1`);
    expect(del.request.method).toBe('DELETE');
    del.flush(null, { status: 204, statusText: 'No Content' });
    await settle(fixture);
    controller.expectOne((r) => r.url === URL).flush({ content: [], page: { hasNext: false } });
  });
});
