import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { expectNoA11yViolations } from '../../../testing/a11y';
import { stubLocalStorage } from '../../../testing/storage';
import { DashboardPage } from './dashboard-page';

describe('DashboardPage', () => {
  let controller: HttpTestingController;

  beforeEach(() => {
    stubLocalStorage();
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])],
    });
    controller = TestBed.inject(HttpTestingController);
  });

  afterEach(() => vi.unstubAllGlobals());

  it('muestra cifras, última revisión y hallazgos recientes', async () => {
    const fixture = TestBed.createComponent(DashboardPage);
    fixture.detectChanges();
    controller.expectOne('/api/v1/dashboard').flush({
      suppliersActive: 12,
      suppliersNotScreened: 2,
      suppliersClean: 6,
      suppliersLowRisk: 2,
      suppliersMediumRisk: 1,
      suppliersHighRisk: 1,
      monitoringEnabled: true,
      nextRunAt: null,
      lastRun: null,
      unreadNotifications: 3,
      recentFindings: [
        {
          supplierId: 's1',
          name: 'Proveedor Uno',
          country: 'PE',
          riskLevel: 'High',
          screeningId: 'sc1',
          screenedAt: '2026-01-26T03:00:00Z',
        },
      ],
    });
    await new Promise((resolve) => setTimeout(resolve));
    fixture.detectChanges();
    const text = (fixture.nativeElement as HTMLElement).textContent!;
    expect(text).toContain('12');
    expect(text).toContain('Proveedor Uno');
    expect(text).toContain('Perú');
    expect(text).toContain('Aún no hay revisiones');
    const link = (fixture.nativeElement as HTMLElement).querySelector('td.name a')!;
    expect(link.getAttribute('href')).toBe('/busquedas/sc1');
    expect(link.textContent).toContain('Proveedor Uno');
    expect((fixture.nativeElement as HTMLElement).querySelector('ui-row-actions')).toBeNull();
    await expectNoA11yViolations(fixture);
  });
});
