import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { stubLocalStorage } from '../../../testing/storage';
import { SECTORS, THIRD_PARTY_TYPES } from '../../entities/inventory';
import { RISK_LEVEL } from '../../entities/labels';
import type { MonitoringScope } from '../../entities/radar.models';
import { MonitoringScopeFields } from './monitoring-scope-fields';

describe('MonitoringScopeFields', () => {
  beforeEach(() => {
    stubLocalStorage();
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
  });

  afterEach(() => vi.unstubAllGlobals());

  it('muestra el texto de cada casilla al filtrar por catÃ¡logo', () => {
    const fixture = TestBed.createComponent(MonitoringScopeFields);
    const scope: MonitoringScope = {
      all: false,
      thirdPartyTypes: [],
      sectors: [],
      countries: [],
      riskLevels: [],
      personTypes: [],
    };
    fixture.componentRef.setInput('scope', scope);
    fixture.detectChanges();

    const labels = Array.from<HTMLLabelElement>(fixture.nativeElement.querySelectorAll('label.check')).map(
      (l) => l.textContent?.trim(),
    );
    const expected = [
      ...Object.values(THIRD_PARTY_TYPES),
      ...Object.values(RISK_LEVEL).map((r) => r.label),
      'Empresa',
      'Persona natural',
      ...Object.values(SECTORS),
    ];
    expect(labels).toEqual(expected);
    for (const label of labels) {
      expect(label).toBeTruthy();
    }
  });

  it('consulta el preview con all=true aunque la API omita las listas y muestra el nÃºmero real', async () => {
    vi.useFakeTimers();
    try {
      const fixture = TestBed.createComponent(MonitoringScopeFields);
      fixture.componentRef.setInput('scope', { all: true } as MonitoringScope);
      fixture.detectChanges();
      await vi.advanceTimersByTimeAsync(300);

      const req = TestBed.inject(HttpTestingController).expectOne((r) => r.url.endsWith('/monitoring/schedules/preview'));
      expect(req.request.params.get('all')).toBe('true');
      req.flush({ suppliers: 2, description: 'Todos' });
      await vi.advanceTimersByTimeAsync(0);
      fixture.detectChanges();

      expect(fixture.nativeElement.querySelector('.count').textContent).toContain('2 proveedores incluidos');
    } finally {
      vi.useRealTimers();
    }
  });

  it('no consulta sin filtros y pide elegir uno', async () => {
    vi.useFakeTimers();
    try {
      const fixture = TestBed.createComponent(MonitoringScopeFields);
      fixture.componentRef.setInput('scope', {
        all: false,
        thirdPartyTypes: [],
        sectors: [],
        countries: [],
        riskLevels: [],
        personTypes: [],
      } satisfies MonitoringScope);
      fixture.detectChanges();
      await vi.advanceTimersByTimeAsync(300);

      TestBed.inject(HttpTestingController).expectNone((r) => r.url.endsWith('/monitoring/schedules/preview'));
      expect(fixture.nativeElement.querySelector('.count').textContent).toContain('Elige al menos un filtro');
    } finally {
      vi.useRealTimers();
    }
  });
});
