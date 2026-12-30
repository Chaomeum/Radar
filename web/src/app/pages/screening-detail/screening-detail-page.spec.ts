import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { ConfirmService } from '../../core/ui/confirm.service';
import { PortalFlags } from '../../core/config/portal-flags';
import { POLL_INTERVAL_MS, ScreeningDetailPage } from './screening-detail-page';

const screening = (status: string) => ({
  id: 'abc',
  status,
  tenant: 'demo-a',
  application: 'x',
  requestedAt: '2026-01-01T00:00:00Z',
  completedAt: null,
  externalReference: null,
  subject: { id: 's', type: 'Company', name: 'ACME', country: 'PE', taxId: null },
  searches: [],
});

describe('ScreeningDetailPage', () => {
  let controller: HttpTestingController;
  const sourceCatalogue = [{ code: 'AM', name: 'Medios adversos' }];

  it('muestra el nombre de la fuente aunque la búsqueda siga en curso', async () => {
    const fixture = TestBed.createComponent(ScreeningDetailPage);
    fixture.componentRef.setInput('id', 'abc');
    fixture.detectChanges();
    controller.match('/api/v1/risk-categories').forEach((r) => r.flush([]));
    controller.expectOne('/api/v1/sources').flush(sourceCatalogue);
    controller.expectOne('/api/v1/screenings/abc').flush({
      ...screening('Running'),
      searches: [{ source: 'AM', status: 'Running' }],
    });
    await vi.advanceTimersByTimeAsync(0);
    fixture.detectChanges();

    const text = (fixture.nativeElement as HTMLElement).textContent!;
    expect(text).toContain('Medios adversos');
  });

  it('explica cuántas fuentes elegidas no aplican y cuáles son', async () => {
    const fixture = TestBed.createComponent(ScreeningDetailPage);
    fixture.componentRef.setInput('id', 'abc');
    fixture.detectChanges();
    controller.match('/api/v1/risk-categories').forEach((r) => r.flush([]));
    controller.expectOne('/api/v1/sources').flush(sourceCatalogue);
    controller.expectOne('/api/v1/screenings/abc').flush({
      ...screening('Running'),
      searches: [
        { id: 'a', source: 'AM', status: 'Running' },
        { id: 'b', source: 'OFAC', status: 'Failed' },
      ],
      selectedCount: 4,
      coverage: {
        selected: 4,
        excluded: 2,
        planned: 2,
        fresh: 0,
        cached: 0,
        skipped: 0,
        failed: 1,
        expired: 0,
        cancelled: 0,
        inProgress: 1,
        reconciled: true,
      },
      notApplicable: [
        { source: 'SUNAT', reason: 'SubjectTypeNotSupported' },
        { source: 'RUES', reason: 'CountryMismatch' },
      ],
    });
    await vi.advanceTimersByTimeAsync(0);
    fixture.detectChanges();

    const root = fixture.nativeElement as HTMLElement;
    const summary = root.querySelector('app-applicability-note')!.textContent!.replace(/\s+/g, ' ');
    expect(summary).toContain('Elegidas 4 · Excluidas 2 · Planificadas 2');
    expect(summary).toContain('Sin caché 0 · Desde caché 0');
    expect(summary).toContain('Con error 1');
    expect(summary).toContain('En curso 1');
    const items = [...root.querySelectorAll('app-applicability-note li')].map((li) =>
      li.textContent!.trim(),
    );
    expect(items).toEqual(['SUNAT · tipo de persona', 'RUES · país']);
  });

  it('no muestra nada cuando el caso no registró las fuentes elegidas', async () => {
    const fixture = TestBed.createComponent(ScreeningDetailPage);
    fixture.componentRef.setInput('id', 'abc');
    fixture.detectChanges();
    await flushPending('Completed');
    controller
      .expectOne('/api/v1/screenings/abc/results')
      .flush({ screeningId: 'abc', status: 'Completed', subjects: [] });
    fixture.detectChanges();

    expect(
      (fixture.nativeElement as HTMLElement).querySelector('app-applicability-note p'),
    ).toBeNull();
  });

  beforeEach(() => {
    vi.useFakeTimers();
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])],
    });
    controller = TestBed.inject(HttpTestingController);
  });

  afterEach(() => vi.useRealTimers());

  const flushPending = async (status: string, extra = {}) => {
    controller.match('/api/v1/risk-categories').forEach((r) => r.flush([]));
    controller.match('/api/v1/sources').forEach((r) => r.flush(sourceCatalogue));
    controller.expectOne('/api/v1/screenings/abc').flush({ ...screening(status), ...extra });
    await vi.advanceTimersByTimeAsync(0);
  };

  it('consulta de nuevo mientras la búsqueda sigue en curso y se detiene al terminar', async () => {
    const fixture = TestBed.createComponent(ScreeningDetailPage);
    fixture.componentRef.setInput('id', 'abc');
    fixture.detectChanges();

    await flushPending('Running');
    await vi.advanceTimersByTimeAsync(POLL_INTERVAL_MS);
    await flushPending('Completed');
    controller.expectOne('/api/v1/screenings/abc/results').flush({
      screeningId: 'abc',
      status: 'Completed',
      subjects: [],
    });
    await vi.advanceTimersByTimeAsync(POLL_INTERVAL_MS * 2);

    controller.verify();
  });

  it.each([false, true])(
    'vuelve a consultar conservando selección personalizada (%s)',
    async (custom) => {
      const fixture = TestBed.createComponent(ScreeningDetailPage);
      fixture.componentRef.setInput('id', 'abc');
      fixture.detectChanges();
      const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);

      await flushPending(
        'Completed',
        custom
          ? {
              scope: 'Custom',
              searches: [{ source: 'FINRA', status: 'Completed' }],
              notApplicable: [{ source: 'SECOP', reason: 'CountryMismatch' }],
            }
          : {},
      );
      controller.expectOne('/api/v1/screenings/abc/results').flush({
        screeningId: 'abc',
        status: 'Completed',
        subjects: [],
      });
      await vi.advanceTimersByTimeAsync(0);
      fixture.detectChanges();

      const button = [
        ...(fixture.nativeElement as HTMLElement).querySelectorAll<HTMLButtonElement>(
          '.status button',
        ),
      ].find((b) => b.textContent!.includes('Volver a consultar'))!;
      button.click();

      const req = controller.expectOne('/api/v1/screenings');
      expect(req.request.body).toEqual({
        subject: { name: 'ACME', type: 'Company', country: 'PE' },
        refresh: true,
        ...(custom ? { scope: 'Custom', sources: ['FINRA', 'SECOP'] } : {}),
      });
      req.flush({ id: 'nuevo' });
      await vi.advanceTimersByTimeAsync(0);
      expect(navigate).toHaveBeenCalledWith(['/busquedas', 'nuevo']);
    },
  );

  it('deja de consultar cuando se destruye la página', async () => {
    const fixture = TestBed.createComponent(ScreeningDetailPage);
    fixture.componentRef.setInput('id', 'abc');
    fixture.detectChanges();

    await flushPending('Running');
    fixture.destroy();
    await vi.advanceTimersByTimeAsync(POLL_INTERVAL_MS * 2);

    controller.verify();
  });

  describe('errores al consultar', () => {
    const start = async () => {
      const fixture = TestBed.createComponent(ScreeningDetailPage);
      fixture.componentRef.setInput('id', 'abc');
      fixture.detectChanges();
      controller.match('/api/v1/risk-categories').forEach((r) => r.flush([]));
      controller.match('/api/v1/sources').forEach((r) => r.flush(sourceCatalogue));
      return fixture;
    };

    it('un 404 explica que puede ser de otro cliente, sin código de soporte, y no vuelve a consultar', async () => {
      const fixture = await start();
      controller
        .expectOne('/api/v1/screenings/abc')
        .flush({ traceId: 't-1' }, { status: 404, statusText: 'Not Found' });
      await vi.advanceTimersByTimeAsync(POLL_INTERVAL_MS * 10);
      fixture.detectChanges();

      const text = (fixture.nativeElement as HTMLElement).textContent!;
      expect(text).toContain('pertenece a otro cliente');
      expect(text).not.toContain('t-1');
      controller.verify();
    });

    it('un 500 reintenta con espera creciente', async () => {
      await start();
      controller
        .expectOne('/api/v1/screenings/abc')
        .flush(null, { status: 500, statusText: 'Error' });
      await vi.advanceTimersByTimeAsync(POLL_INTERVAL_MS * 2 - 1);
      controller.expectNone('/api/v1/screenings/abc');

      await vi.advanceTimersByTimeAsync(1);
      controller
        .expectOne('/api/v1/screenings/abc')
        .flush(null, { status: 500, statusText: 'Error' });
      await vi.advanceTimersByTimeAsync(POLL_INTERVAL_MS * 4 - 1);
      controller.expectNone('/api/v1/screenings/abc');
      await vi.advanceTimersByTimeAsync(1);
      controller.expectOne('/api/v1/screenings/abc').flush(screening('Completed'));
      controller.match('/api/v1/screenings/abc/results').forEach((r) => r.flush({ subjects: [] }));
    });
  });

  it('no cancela la búsqueda si el usuario no confirma', async () => {
    const ask = vi.spyOn(TestBed.inject(ConfirmService), 'ask').mockResolvedValue(false);
    const fixture = TestBed.createComponent(ScreeningDetailPage);
    fixture.componentRef.setInput('id', 'abc');
    fixture.detectChanges();
    await flushPending('Running');

    await (fixture.componentInstance as unknown as { cancel(): Promise<void> }).cancel();

    expect(ask).toHaveBeenCalledOnce();
    controller.expectNone((r) => r.url.endsWith('/cancel'));
  });
  describe('evidencias', () => {
    const open = async () => {
      TestBed.inject(PortalFlags).showEvidenceAndFollowUp.set(true);
      const fixture = TestBed.createComponent(ScreeningDetailPage);
      fixture.componentRef.setInput('id', 'abc');
      fixture.detectChanges();
      controller.match('/api/v1/risk-categories').forEach((r) => r.flush([]));
      controller.expectOne('/api/v1/screenings/abc').flush({
        ...screening('Completed'),
        searches: [{ id: 'q1', source: 'OFAC', status: 'Completed', steps: [] }],
      });
      await vi.advanceTimersByTimeAsync(0);
      controller.expectOne('/api/v1/screenings/abc/results').flush({
        screeningId: 'abc',
        status: 'Completed',
        subjects: [
          {
            sources: [
              {
                source: 'OFAC',
                sourceName: 'OFAC',
                category: 'Sanctions',
                status: 'Completed',
                result: {
                  retrievedAt: '2026-01-01T00:00:00Z',
                  findings: [],
                  evidences: [
                    {
                      id: 'ev1',
                      kind: 'html',
                      sourceUrl: null,
                      contentHash: 'abcdef1234567890',
                      createdAt: '2026-01-01T00:00:00Z',
                      href: '/api/v1/evidences/ev1/content',
                    },
                  ],
                },
              },
            ],
          },
        ],
      });
      await vi.advanceTimersByTimeAsync(0);
      fixture.detectChanges();
      return fixture;
    };

    it('lista la evidencia y la descarga con su nombre de archivo', async () => {
      const page = (await open()).nativeElement as HTMLElement;
      const createObjectURL = vi.fn().mockReturnValue('blob:evidencia');
      const revokeObjectURL = vi.fn();
      vi.stubGlobal('URL', Object.assign(URL, { createObjectURL, revokeObjectURL }));
      const click = vi
        .spyOn(HTMLAnchorElement.prototype, 'click')
        .mockImplementation(() => undefined);

      const button = page.querySelector('.evidences button') as HTMLButtonElement;
      expect(button.textContent).toContain('Descargar');
      button.click();
      controller
        .expectOne('/api/v1/evidences/ev1/content')
        .flush(new Blob(['<html></html>'], { type: 'text/html' }));
      await vi.advanceTimersByTimeAsync(0);

      expect(createObjectURL).toHaveBeenCalled();
      const anchor = click.mock.contexts[0] as HTMLAnchorElement;
      expect(anchor.download).toBe('evidencia-ev1.html');
      expect(revokeObjectURL).toHaveBeenCalledWith('blob:evidencia');
      click.mockRestore();
    });

    it('avisa con un mensaje claro cuando la evidencia ya no existe', async () => {
      const fixture = await open();
      const page = fixture.nativeElement as HTMLElement;

      (page.querySelector('.evidences button') as HTMLButtonElement).click();
      controller
        .expectOne('/api/v1/evidences/ev1/content')
        .flush(null, { status: 404, statusText: 'Not Found' });
      await vi.advanceTimersByTimeAsync(0);
      fixture.detectChanges();
      const alert = page.querySelector('.evidences [role="alert"]');

      expect(alert?.textContent).toContain('ya no está disponible');
    });
  });
});
