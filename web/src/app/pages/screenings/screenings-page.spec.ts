import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { expectNoA11yViolations } from '../../../testing/a11y';
import { stubLocalStorage } from '../../../testing/storage';
import { ScreeningsPage } from './screenings-page';

describe('ScreeningsPage', () => {
  let controller: HttpTestingController;

  beforeEach(() => {
    stubLocalStorage();
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])],
    });
    controller = TestBed.inject(HttpTestingController);
  });

  afterEach(() => vi.unstubAllGlobals());

  it('abre el resultado desde el nombre y solo deja la descarga como acción de la fila', async () => {
    const fixture = TestBed.createComponent(ScreeningsPage);
    fixture.detectChanges();
    controller
      .expectOne((r) => r.url === '/api/v1/screenings')
      .flush({
        content: [
          {
            id: 'sc1',
            subjectName: 'Proveedor Uno',
            subjectType: 'Company',
            requestedBy: 'ana@example.org',
            origin: 'Manual',
            status: 'Completed',
            requestedAt: '2026-01-26T03:00:00Z',
            completedAt: '2026-01-26T03:01:00Z',
          },
        ],
        page: { number: 0, size: 10, totalElements: 1, totalPages: 1, first: true, last: true },
      });
    await new Promise((resolve) => setTimeout(resolve));
    fixture.detectChanges();
    const root = fixture.nativeElement as HTMLElement;
    const link = root.querySelector('tbody td.name a')!;
    expect(link.getAttribute('href')).toBe('/busquedas/sc1');
    expect(link.textContent).toContain('Proveedor Uno');
    expect(root.querySelector('[aria-label^="Ver resultados"]')).toBeNull();
    expect(root.querySelector('[aria-label^="Descargar reporte PDF"]')).not.toBeNull();
    await expectNoA11yViolations(fixture);
  });
});
