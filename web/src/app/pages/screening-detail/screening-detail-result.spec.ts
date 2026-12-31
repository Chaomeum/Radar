import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { expectNoA11yViolations } from '../../../testing/a11y';
import { PortalFlags } from '../../core/config/portal-flags';
import { HelpService } from '../../core/help/help.service';
import { RELEVANCE_HINT } from '../../entities/relevance';
import { HelpPanel } from '../../widgets/app-shell/help-panel';
import { ScreeningDetailPage } from './screening-detail-page';

describe('ScreeningDetailPage · resultado de la búsqueda', () => {
  let controller: HttpTestingController;

  beforeEach(() => {
    vi.useFakeTimers();
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])],
    });
    controller = TestBed.inject(HttpTestingController);
  });

  afterEach(() => vi.useRealTimers());

  const finding = {
    id: 'f1',
    findingType: 'AdverseMedia',
    riskCategory: null,
    severity: 'High',
    criterion: null,
    involvement: 'Accused',
    classifierVersion: null,
    relevance: 0.87,
    matchedName: null,
    matchedDocument: null,
    score: null,
    description: 'Nota de prensa',
    eventDate: null,
    amount: null,
    url: null,
  };

  const open = async (
    reviewCode: string | null = null,
    high = true,
    partial = false,
    cached = false,
    source = 'MEDIA',
    identityEvidence: string | null = null,
  ) => {
    const fixture = TestBed.createComponent(ScreeningDetailPage);
    fixture.componentRef.setInput('id', 'abc');
    fixture.detectChanges();
    controller.match('/api/v1/risk-categories').forEach((r) => r.flush([]));
    controller.expectOne('/api/v1/screenings/abc').flush({
      id: 'abc',
      ...(cached
        ? {
            coverage: {
              selected: 2,
              excluded: 0,
              planned: 1,
              fresh: 0,
              cached: 1,
              skipped: 0,
              failed: 0,
              expired: 0,
              cancelled: 0,
              inProgress: 0,
              reconciled: false,
            },
          }
        : {}),
      status: 'Completed',
      requestedAt: '2026-01-01T00:00:00Z',
      subject: { id: 's', type: 'Company', name: 'ACME', country: 'PE', taxId: null },
      searches: [
        {
          id: 'q1',
          source,
          fromCache: cached,
          status: 'Completed',
          executionProfile: 'Dotnet',
          steps: [{ name: 'Query', state: 'Done', at: null, detail: null }],
        },
      ],
    });
    await vi.advanceTimersByTimeAsync(0);
    controller.expectOne('/api/v1/screenings/abc/results').flush({
      screeningId: 'abc',
      status: 'Completed',
      subjects: [
        {
          riskLevel: high ? 'High' : 'None',
          sources: [
            {
              source,
              reviewCode,
              sourceName: 'Medios',
              category: 'AdverseMedia',
              status: 'Completed',
              result: {
                retrievedAt: '2026-01-01T00:00:00Z',
                isPartial: partial,
                findings: high ? [{ ...finding, identityEvidence }] : [],
                evidences: [
                  {
                    id: 'ev1',
                    kind: 'html',
                    sourceUrl: null,
                    contentHash: null,
                    createdAt: '2026-01-01T00:00:00Z',
                    href: '/x',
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

  it('muestra la fecha de caché y advierte cuando falta una fuente elegida', async () => {
    const page = (await open(null, false, false, true)).nativeElement as HTMLElement;
    expect(page.querySelector('.risk')?.textContent).toContain('No concluyente');
    expect(page.textContent).toContain('El total elegido');
    expect(page.querySelector('.summary-block')?.textContent).toMatch(
      /caché\s*·\s*\d{2}\/\d{2}\/\d{4}/,
    );
  });

  it.each([
    ['FINRA', 'número CRD'],
    ['WBDEBARRED', 'no verificó el RUC'],
    ['OFAC', 'Solo nombre'],
  ])('advierte del cotejo por nombre en %s sin cambiar el riesgo', async (source, hint) => {
    const page = (await open('VerifyIdentity', true, false, false, source, 'NameOnly'))
      .nativeElement as HTMLElement;
    expect(page.querySelector('.risk')?.textContent).toContain('Riesgo alto');
    expect(page.textContent).toContain('Identidad pendiente');
    expect(page.querySelector('.findings')?.textContent).toContain(hint);
  });

  it('distingue el documento de OFAC sin declarar identidad confirmada', async () => {
    const page = (await open(null, true, false, false, 'OFAC', 'DocumentMatch'))
      .nativeElement as HTMLElement;
    expect(page.querySelector('.findings')?.textContent).toContain('Documento coincidente');
    expect(page.textContent).not.toContain('Identidad pendiente');
  });

  it.each([
    ['VerifySubjectType', 'Verifica el tipo de sujeto'],
    ['VerifyNewsContext', 'Revisa el rol del tercero'],
    ['ProcessingLimit', 'límite de procesamiento'],
    ['MissingSeverity', 'sin severidad determinada'],
    ['PartialResult', 'respondió parcialmente'],
    ['FutureCode', 'pendiente de revisión'],
  ])('avisa sin declarar un resultado limpio para %s', async (code, message) => {
    const page = (await open(code, false)).nativeElement as HTMLElement;
    expect(page.querySelector('.risk')?.textContent).toContain('No concluyente');
    expect(page.textContent).toContain(message);
    expect(page.textContent).not.toContain('Sin coincidencias');
  });

  it('conserva el riesgo alto con cobertura parcial incluso con la API anterior', async () => {
    const page = (await open(null, true, true)).nativeElement as HTMLElement;
    expect(page.querySelector('.risk')?.textContent).toContain('Riesgo alto');
    expect(page.textContent).toContain('respondió parcialmente');
  });

  it('reserva sin hallazgos para una búsqueda completa', async () => {
    const page = (await open(null, false)).nativeElement as HTMLElement;
    expect(page.querySelector('.risk')?.textContent).toContain('Sin hallazgos');
    expect(page.textContent).not.toContain('pendiente de revisión');
  });

  it('muestra la relevancia como columna en porcentaje con su explicación', async () => {
    const page = (await open()).nativeElement as HTMLElement;
    const table = page.querySelector('table[aria-label="Hallazgos"]')!;
    const headers = [...table.querySelectorAll('th')].map((th) => th.textContent!.trim());
    const column = headers.findIndex((h) => h.startsWith('Relevancia'));

    expect(column).toBeGreaterThan(-1);
    expect(table.querySelectorAll('tbody td')[column].textContent!.trim()).toBe('87 %');
    expect(table.querySelector('th abbr')!.getAttribute('title')).toBe(RELEVANCE_HINT);
    expect(table.querySelector('tbody')!.textContent).not.toContain('Relevancia:');
  });

  it('la leyenda vive en «Ayuda»: el enlace abre el panel y la leyenda muestra sus tres tablas', async () => {
    const fixture = await open();
    const page = fixture.nativeElement as HTMLElement;
    const help = TestBed.inject(HelpService);

    expect(page.querySelector('app-risk-legend')).toBeNull();
    expect(help.topic()!.title()).toBe('¿Cómo leer estos resultados?');
    const link = page.querySelector<HTMLButtonElement>('.legend-hint button')!;
    expect(link.textContent!.trim()).toBe('¿Cómo leer estos resultados?');
    link.click();
    expect(help.opened()).toBe(true);

    const panel = TestBed.createComponent(HelpPanel);
    panel.detectChanges();
    const section = (panel.nativeElement as HTMLElement).querySelector(
      'section[aria-labelledby="ayuda-pagina"]',
    )!;
    expect(section.querySelectorAll('app-risk-legend table').length).toBe(3);

    fixture.destroy();
    panel.detectChanges();
    expect(help.topic()).toBeNull();
    expect((panel.nativeElement as HTMLElement).querySelector('app-risk-legend')).toBeNull();
  });

  it('muestra las fuentes contraídas aunque tengan riesgo alto', async () => {
    const page = (await open()).nativeElement as HTMLElement;
    const sources = [...page.querySelectorAll<HTMLDetailsElement>('details.source')];

    expect(sources.length).toBe(1);
    expect(sources.every((d) => !d.open)).toBe(true);
  });

  it('oculta Evidencia y Seguimiento por defecto', async () => {
    const page = (await open()).nativeElement as HTMLElement;

    expect(page.querySelector('.evidences')).toBeNull();
    expect(page.querySelector('.trace')).toBeNull();
    expect(page.textContent).not.toContain('Seguimiento');
    expect(page.textContent).not.toContain('Evidencia');
  });

  it('los muestra cuando la bandera showEvidenceAndFollowUp está activa', async () => {
    TestBed.inject(PortalFlags).showEvidenceAndFollowUp.set(true);
    const page = (await open()).nativeElement as HTMLElement;

    expect(page.querySelector('.evidences h4')!.textContent).toBe('Evidencia');
    expect(page.querySelector('.trace summary')!.textContent).toContain('Seguimiento');
  });

  it('no tiene violaciones de accesibilidad (axe)', async () => {
    const fixture = await open();
    vi.useRealTimers();
    await expectNoA11yViolations(fixture);
  });
});
