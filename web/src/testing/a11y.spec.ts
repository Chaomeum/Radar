import { Type } from '@angular/core';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { ExecutionsPage } from '../app/pages/executions/executions-page';
import { IntegrationPage } from '../app/pages/integration/integration-page';
import { NewScreeningPage } from '../app/pages/new-screening/new-screening-page';
import { ScreeningDetailPage } from '../app/pages/screening-detail/screening-detail-page';
import { ScreeningsPage } from '../app/pages/screenings/screenings-page';
import { SourcesPage } from '../app/pages/sources/sources-page';
import { TenantsPage } from '../app/pages/tenants/tenants-page';
import { UsersPage } from '../app/pages/users/users-page';
import { LoginScreen } from '../app/widgets/login-screen/login-screen';
import { expectNoA11yViolations } from './a11y';
import { stubLocalStorage } from './storage';

const source = {
  code: 'OFAC',
  name: 'OFAC',
  description: 'Lista SDN',
  country: 'INT',
  category: 'Sanctions',
  isActive: true,
  selected: true,
  subjectTypes: ['Company'],
  requirements: [],
  cacheTtlHours: 24,
  timeoutSeconds: 30,
};
const page = { content: [], page: 0, size: 20, totalElements: 0, totalPages: 0 };
const application = {
  id: 'a',
  code: 'ihub-ai',
  name: 'iHub AI',
  isActive: true,
  tenants: [{ code: 'aenza', name: 'Aenza', isActive: true, sources: ['OFAC'] }],
};
const tenant = { id: '1', code: 'aenza', name: 'Aenza', isActive: true, applications: ['ihub-ai'] };
const user = { id: 'u', email: 'ana@ey.com', displayName: 'Ana', role: 'Admin', isActive: true, lastLoginAt: null };

const bodyFor = (url: string): unknown => {
  if (url.endsWith('/admin/applications')) return { content: [application] };
  if (url.endsWith('/admin/tenants')) return { content: [tenant] };
  if (url.endsWith('/admin/users')) return [user];
  if (url.includes('/admin/sources') || url.endsWith('/sources')) return [source];
  if (url.includes('/screenings/abc/results')) return { screeningId: 'abc', status: 'Completed', subjects: [] };
  if (url.endsWith('/screenings/abc')) {
    return {
      id: 'abc',
      status: 'Completed',
      tenant: 'aenza',
      application: 'ihub-ai',
      requestedAt: '2026-01-01T00:00:00Z',
      completedAt: '2026-01-01T00:01:00Z',
      externalReference: null,
      subject: { id: 's', type: 'Company', name: 'ACME', country: 'PE', taxId: null },
      searches: [],
    };
  }
  if (url.includes('/admin/') || url.includes('/screenings')) return page;
  return [];
};

describe('accesibilidad (axe-core)', () => {
  let controller: HttpTestingController;

  beforeEach(() => {
    stubLocalStorage();
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])],
    });
    controller = TestBed.inject(HttpTestingController);
  });

  afterEach(() => vi.unstubAllGlobals());

  const audit = async (component: Type<unknown>, inputs: Record<string, unknown> = {}) => {
    const fixture = TestBed.createComponent(component);
    for (const [name, value] of Object.entries(inputs)) {
      fixture.componentRef.setInput(name, value);
    }
    fixture.detectChanges();
    for (let i = 0; i < 3; i++) {
      await new Promise((resolve) => setTimeout(resolve));
      controller.match(() => true).forEach((r) => r.flush(bodyFor(r.request.url) as object));
      fixture.detectChanges();
    }
    await expectNoA11yViolations(fixture);
    return fixture;
  };

  it('Nueva búsqueda', () => audit(NewScreeningPage).then(() => undefined));
  it('Resultados', () => audit(ScreeningsPage).then(() => undefined));
  it('Detalle de búsqueda', () => audit(ScreeningDetailPage, { id: 'abc' }).then(() => undefined));
  it('Fuentes', () => audit(SourcesPage).then(() => undefined));
  it('Clientes y fuentes', () => audit(TenantsPage).then(() => undefined));
  it('Historial de ejecuciones', () => audit(ExecutionsPage).then(() => undefined));
  it('Integración', () => audit(IntegrationPage).then(() => undefined));
  it('Usuarios', () => audit(UsersPage).then(() => undefined));
  it('Inicio de sesión', () => audit(LoginScreen).then(() => undefined));

  it('Fuentes con el diálogo de edición abierto', async () => {
    const fixture = await audit(SourcesPage);
    (fixture.nativeElement as HTMLElement).querySelector<HTMLButtonElement>('.icon-btn, button[aria-label^="Editar"]')?.click();
    await expectNoA11yViolations(fixture);
  });
});
