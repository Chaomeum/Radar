import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ConfirmService } from '../../core/ui/confirm.service';
import type { ApiKeyView } from '../../entities/radar.models';
import { ApplicationApiKeys } from './application-api-keys';

const URL = '/api/v1/admin/applications/ihub-ai/api-keys';

const key = (
  id: string,
  status: ApiKeyView['status'],
  createdAt: string,
  extra: Partial<ApiKeyView> = {},
): ApiKeyView => ({
  id,
  keyId: `k${id}`.padEnd(8, 'x'),
  roles: ['Screenings.Create'],
  status,
  createdAt,
  createdBy: 'admin',
  expiresAt: '2027-01-01T00:00:00Z',
  revokedAt: null,
  revokedBy: null,
  lastUsedAt: null,
  ...extra,
});

describe('ApplicationApiKeys', () => {
  let controller: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    controller = TestBed.inject(HttpTestingController);
  });

  const settle = async (fixture: { detectChanges(): void }) => {
    await new Promise((resolve) => setTimeout(resolve));
    fixture.detectChanges();
  };

  const open = async (keys: ApiKeyView[]) => {
    const fixture = TestBed.createComponent(ApplicationApiKeys);
    fixture.componentRef.setInput('code', 'ihub-ai');
    fixture.componentRef.setInput('name', 'Forensic Hub');
    fixture.detectChanges();
    controller.expectOne(URL).flush(keys);
    await settle(fixture);
    return { fixture, root: fixture.nativeElement as HTMLElement };
  };

  const toggleButton = (root: HTMLElement) =>
    [...root.querySelectorAll('button')].find(
      (b) => b.textContent?.trim() === 'Emitir clave',
    ) as HTMLButtonElement;

  const openForm = (fixture: { detectChanges(): void }, root: HTMLElement) => {
    toggleButton(root).click();
    fixture.detectChanges();
  };

  const issueButton = (root: HTMLElement) =>
    root.querySelector('form.issue button[type="submit"]') as HTMLButtonElement;

  it('lista las claves, la más nueva primero, con su estado', async () => {
    const { root } = await open([
      key('1', 'Revoked', '2026-01-01T00:00:00Z'),
      key('2', 'Active', '2026-03-01T00:00:00Z'),
      key('3', 'Expired', '2026-02-01T00:00:00Z'),
    ]);
    const rows = [...root.querySelectorAll('tbody tr')].map((r) => r.textContent ?? '');
    expect(rows.length).toBe(3);
    expect(rows[0]).toContain('Activa');
    expect(rows[1]).toContain('Vencida');
    expect(rows[2]).toContain('Revocada');
    expect(rows[0]).toContain('Nunca');
  });

  it('muestra vencimiento relativo, último uso relativo y creación solo como detalle', async () => {
    const soon = new Date(Date.now() + 12.5 * 86_400_000).toISOString();
    const used = new Date(Date.now() - 3 * 3_600_000).toISOString();
    const { root } = await open([
      key('1', 'Active', '2026-03-01T00:00:00Z', { expiresAt: soon, lastUsedAt: used }),
    ]);
    const cells = root.querySelectorAll('tbody tr td');
    const text = [...cells].map((c) => c.textContent ?? '').join('|');
    expect(text).toContain('en 12 días');
    expect(text).toContain('hace 3 h');
    const row = root.querySelector('tbody tr')!;
    expect(row.querySelector('th')!.getAttribute('title')).toContain('admin');
    expect(root.querySelector('thead')!.textContent).not.toContain('Creada');
  });

  it('mantiene el formulario de emisión plegado hasta pulsar Emitir clave', async () => {
    const { fixture, root } = await open([]);
    expect(root.querySelector('form.issue')).toBeNull();
    expect(toggleButton(root).getAttribute('aria-expanded')).toBe('false');
    openForm(fixture, root);
    expect(root.querySelector('form.issue')).not.toBeNull();
    expect(toggleButton(root).getAttribute('aria-expanded')).toBe('true');
  });

  it('deshabilita Emitir y lo explica con 2 claves activas', async () => {
    const { root } = await open([
      key('1', 'Active', '2026-01-01T00:00:00Z'),
      key('2', 'Active', '2026-02-01T00:00:00Z'),
    ]);
    expect(toggleButton(root).disabled).toBe(true);
    expect(root.textContent).toContain('Ya hay 2 claves activas');
  });

  it('emite una clave, la muestra una vez y la borra al cerrar', async () => {
    const { fixture, root } = await open([]);
    openForm(fixture, root);
    const roleBox = root.querySelector('input[type="checkbox"]') as HTMLInputElement;
    expect(issueButton(root).disabled).toBe(true);
    roleBox.click();
    fixture.detectChanges();
    expect(issueButton(root).disabled).toBe(false);

    issueButton(root).click();
    const req = controller.expectOne((r) => r.method === 'POST' && r.url === URL);
    expect(req.request.body).toEqual({ roles: ['Screenings.Create'], expiresInDays: 180 });
    req.flush({
      id: '9',
      keyId: 'abcd1234',
      key: 'rdr_abcd1234_secret',
      roles: ['Screenings.Create'],
      createdAt: '2026-04-01T00:00:00Z',
      expiresAt: '2026-09-28T00:00:00Z',
    });
    await settle(fixture);
    controller.expectOne(URL).flush([]);
    await settle(fixture);

    const input = root.querySelector('#issued-key') as HTMLInputElement;
    expect(input.value).toBe('rdr_abcd1234_secret');
    expect(root.textContent).toContain('no se volverá a mostrar');

    (
      [...root.querySelector('[role="alertdialog"]')!.querySelectorAll('button')].find(
        (b) => b.textContent?.trim() === 'Cerrar',
      ) as HTMLButtonElement
    ).click();
    fixture.detectChanges();
    expect(root.querySelector('#issued-key')).toBeNull();
    expect(root.textContent).not.toContain('rdr_abcd1234_secret');
  });

  it('revoca con confirmación y llama a DELETE', async () => {
    const confirm = TestBed.inject(ConfirmService);
    vi.spyOn(confirm, 'ask').mockResolvedValue(true);
    const { fixture, root } = await open([key('7', 'Active', '2026-01-01T00:00:00Z')]);
    (root.querySelector('tbody button') as HTMLButtonElement).click();
    await settle(fixture);
    controller
      .expectOne((r) => r.method === 'DELETE' && r.url === `${URL}/7`)
      .flush(null, { status: 204, statusText: 'No Content' });
    await settle(fixture);
    controller.expectOne(URL).flush([key('7', 'Revoked', '2026-01-01T00:00:00Z')]);
    await settle(fixture);
    expect(root.textContent).toContain('Revocada');
  });

  it('no revoca si se cancela la confirmación', async () => {
    vi.spyOn(TestBed.inject(ConfirmService), 'ask').mockResolvedValue(false);
    const { fixture, root } = await open([key('7', 'Active', '2026-01-01T00:00:00Z')]);
    (root.querySelector('tbody button') as HTMLButtonElement).click();
    await settle(fixture);
    controller.expectNone((r) => r.method === 'DELETE');
  });

  it.each([
    ['API_KEY_LIMIT_REACHED', 409, '2 claves activas'],
    ['API_KEY_ROLE_NOT_ALLOWED', 400, 'al menos un rol permitido'],
  ])('traduce %s a español', async (code, status, text) => {
    const { fixture, root } = await open([]);
    openForm(fixture, root);
    (root.querySelector('input[type="checkbox"]') as HTMLInputElement).click();
    fixture.detectChanges();
    issueButton(root).click();
    controller
      .expectOne((r) => r.method === 'POST')
      .flush({ code }, { status, statusText: 'Error' });
    await settle(fixture);
    const alert = root.querySelector('[role="alert"]')!;
    expect(alert.textContent).toContain(text);
    expect(alert.textContent).not.toContain(code);
  });
});
