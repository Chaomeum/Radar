import { HttpErrorResponse, provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { RadarApi, errorMessage, ERROR_MESSAGES } from './radar-api';
import './admin-error-messages';
import contract from '../../../../../contracts/openapi/radar-v1.json';

describe('RadarApi', () => {
  let api: RadarApi;
  let controller: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    api = TestBed.inject(RadarApi);
    controller = TestBed.inject(HttpTestingController);
  });

  afterEach(() => controller.verify());

  it('crea la búsqueda con Idempotency-Key y el sujeto anidado', async () => {
    const promise = api.createScreening(
      { subject: { name: 'ACME', type: 'Company', country: 'PE' } },
      'key-1',
    );

    const req = controller.expectOne('/api/v1/screenings');
    expect(req.request.method).toBe('POST');
    expect(req.request.headers.get('Idempotency-Key')).toBe('key-1');
    expect(req.request.body.subject.name).toBe('ACME');
    req.flush({ id: '1' });
    expect((await promise).id).toBe('1');
  });

  it('pagina y filtra el historial', async () => {
    const promise = api.screenings(2, 10, 'Completed');

    const req = controller.expectOne((r) => r.url === '/api/v1/screenings');
    expect(req.request.params.get('page')).toBe('2');
    expect(req.request.params.get('size')).toBe('10');
    expect(req.request.params.get('status')).toBe('Completed');
    req.flush({ content: [], page: {} });
    await promise;
  });

  it('pide la bandeja de todos los clientes y marca leída con el cliente de la notificación', async () => {
    const list = api.adminNotifications(0, 8, { tenantId: 't1', unread: true });
    const listReq = controller.expectOne((r) => r.url === '/api/v1/admin/notifications');
    expect(listReq.request.params.get('tenantId')).toBe('t1');
    expect(listReq.request.params.get('unread')).toBe('true');
    listReq.flush({ content: [], page: {} });
    await list;

    const read = api.markNotificationRead('n1', 'demo-b');
    const readReq = controller.expectOne('/api/v1/notifications/n1/read');
    expect(readReq.request.headers.get('X-Radar-Tenant')).toBe('demo-b');
    readReq.flush({ updated: 1 });
    await read;
  });

  it('recorre todas las páginas al listar clientes', async () => {
    const promise = api.adminTenants();

    const first = controller.expectOne((r) => r.url === '/api/v1/admin/tenants');
    expect(first.request.params.get('page')).toBe('0');
    first.flush({
      content: Array.from({ length: 100 }, (_, i) => ({ code: `t${i}` })),
      page: { hasNext: true },
    });
    await Promise.resolve();
    const second = controller.expectOne((r) => r.url === '/api/v1/admin/tenants');
    expect(second.request.params.get('page')).toBe('1');
    second.flush({
      content: Array.from({ length: 50 }, (_, i) => ({ code: `u${i}` })),
      page: { hasNext: false },
    });
    expect(await promise).toHaveLength(150);
  });

  it('cambia y restaura una dirección de la fuente y lee su historial', async () => {
    const change = api.changeSourceEndpoint('SUNAT', 'nested.listUrl', 'https://a.example/x');
    const put = controller.expectOne('/api/v1/admin/sources/SUNAT/endpoints/nested.listUrl');
    expect(put.request.method).toBe('PUT');
    expect(put.request.body).toEqual({ url: 'https://a.example/x' });
    put.flush({ key: 'nested.listUrl', url: 'https://a.example/x', isDefault: false });
    expect((await change).isDefault).toBe(false);

    const restore = api.restoreSourceEndpoint('SUNAT', 'nested.listUrl');
    const del = controller.expectOne('/api/v1/admin/sources/SUNAT/endpoints/nested.listUrl');
    expect(del.request.method).toBe('DELETE');
    del.flush({ key: 'nested.listUrl', url: 'https://b.example/', isDefault: true });
    await restore;

    const history = api.sourceEndpointChanges('SUNAT', 1, 5);
    const get = controller.expectOne((r) => r.url === '/api/v1/sources/SUNAT/endpoints/changes');
    expect(get.request.params.get('page')).toBe('1');
    expect(get.request.params.get('size')).toBe('5');
    get.flush({ content: [], page: {} });
    await history;
  });

  it('guarda las fuentes del cliente', async () => {
    const promise = api.saveTenantSources(['OFAC']);

    const req = controller.expectOne('/api/v1/tenant/sources');
    expect(req.request.method).toBe('PUT');
    expect(req.request.body).toEqual({ sources: ['OFAC'] });
    req.flush([]);
    await promise;
  });

  it('sube el logo del cliente como multipart y lo lee como imagen', async () => {
    const upload = api.uploadTenantLogo(
      'acme',
      new Blob(['png'], { type: 'image/png' }),
      'logo.png',
    );
    const put = controller.expectOne('/api/v1/admin/tenants/acme/logo');
    expect(put.request.method).toBe('PUT');
    expect((put.request.body as FormData).get('file')).toBeInstanceOf(Blob);
    put.flush({ code: 'acme', logoVersion: 'abc' });
    expect((await upload).logoVersion).toBe('abc');

    const read = api.tenantLogo('acme');
    const get = controller.expectOne('/api/v1/me/tenants/acme/logo');
    expect(get.request.responseType).toBe('blob');
    get.flush(new Blob(['png'], { type: 'image/png' }));
    expect(await read).toBeInstanceOf(Blob);
  });

  it('explica en español el error por su estado HTTP y añade el detalle técnico de la API', () => {
    const error = new HttpErrorResponse({
      status: 400,
      error: { detail: 'The country is not recognized.' },
    });
    expect(errorMessage(error)).toBe(
      'Los datos enviados no son válidos. Detalle: The country is not recognized.',
    );
  });

  it('explica en español un fallo de red', () => {
    expect(errorMessage(new HttpErrorResponse({ status: 0 }))).toBe(
      'No se pudo conectar con el servidor.',
    );
  });

  it('prefiere el mensaje del code estable sobre el texto del servidor', () => {
    const error = new HttpErrorResponse({
      status: 404,
      error: { code: 'SCREENING_NOT_FOUND', detail: 'Screening 123 not found.' },
    });
    expect(errorMessage(error)).toBe('La búsqueda no existe.');
  });

  it('usa el estado HTTP y el detalle cuando el code no está en el catálogo del portal', () => {
    const error = new HttpErrorResponse({
      status: 400,
      error: { code: 'INVALID_FIELD', detail: 'Name is required.' },
    });
    expect(errorMessage(error)).toBe(
      'Los datos enviados no son válidos. Detalle: Name is required.',
    );
  });

  it('mapea todos los code de negocio del contrato OpenAPI', () => {
    const description = (contract as { info: { description: string } }).info.description;
    const codes = [...description.matchAll(/\| \d{3} \| `([A-Z_]+)` \|/g)].map((match) => match[1]);
    const generic = ['INVALID_FIELD', 'BAD_REQUEST'];
    expect(codes.length).toBeGreaterThan(10);
    expect(codes.filter((code) => !generic.includes(code) && !(code in ERROR_MESSAGES))).toEqual(
      [],
    );
  });
});
