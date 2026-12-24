import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { identityInterceptor } from './identity.interceptor';
import { stubLocalStorage } from '../../../testing/storage';
import { TenantService } from '../tenant/tenant.service';

describe('identityInterceptor', () => {
  let http: HttpClient;
  let controller: HttpTestingController;

  afterEach(() => vi.unstubAllGlobals());

  beforeEach(() => {
    stubLocalStorage();
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(withInterceptors([identityInterceptor])),
        provideHttpClientTesting(),
      ],
    });
    http = TestBed.inject(HttpClient);
    controller = TestBed.inject(HttpTestingController);
  });

  it('agrega aplicación y cliente a las llamadas de la API', () => {
    TestBed.inject(TenantService).select('demo-b');
    http.get('/api/v1/sources').subscribe();

    const req = controller.expectOne('/api/v1/sources');
    expect(req.request.headers.get('X-Radar-Tenant')).toBe('demo-b');
    expect(req.request.headers.get('X-Radar-Application')).toBe('radar-dev-local');
  });

  it('usa como aplicación el proyecto elegido en el portal', () => {
    const service = TestBed.inject(TenantService);
    service.setProjects([
      { code: 'radar-dev-local', name: 'Radar', tenants: [{ code: 'demo-a', name: 'A' }] },
      { code: 'ihub-ai', name: 'iHub AI', tenants: [{ code: 'aenza', name: 'Aenza' }] },
    ]);
    service.selectProject('ihub-ai');
    http.get('/api/v1/sources').subscribe();

    const req = controller.expectOne('/api/v1/sources');
    expect(req.request.headers.get('X-Radar-Application')).toBe('ihub-ai');
    expect(req.request.headers.get('X-Radar-Tenant')).toBe('aenza');
  });

  it('respeta el cliente que la llamada ya indica', () => {
    TestBed.inject(TenantService).select('demo-b');
    http
      .post('/api/v1/notifications/n1/read', {}, { headers: { 'X-Radar-Tenant': 'demo-a' } })
      .subscribe();

    const req = controller.expectOne('/api/v1/notifications/n1/read');
    expect(req.request.headers.get('X-Radar-Tenant')).toBe('demo-a');
  });

  it('no toca llamadas ajenas a la API', () => {
    http.get('/otra/ruta').subscribe();

    const req = controller.expectOne('/otra/ruta');
    expect(req.request.headers.has('X-Radar-Tenant')).toBe(false);
  });
});
