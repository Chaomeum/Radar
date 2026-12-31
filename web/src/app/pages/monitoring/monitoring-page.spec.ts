import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { expectNoA11yViolations } from '../../../testing/a11y';
import { stubLocalStorage } from '../../../testing/storage';
import { AuthService } from '../../core/auth/auth.service';
import { ERROR_MESSAGES } from '../../core/api/radar-api';
import { ConfirmService } from '../../core/ui/confirm.service';
import { MonitoringPage } from './monitoring-page';

describe('MonitoringPage', () => {
  let controller: HttpTestingController;

  beforeEach(() => {
    stubLocalStorage();
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])],
    });
    controller = TestBed.inject(HttpTestingController);
  });

  afterEach(() => vi.unstubAllGlobals());

  const schedule = {
    id: 'sc-1',
    name: 'Críticos',
    isDefault: false,
    enabled: true,
    frequency: 'Weekly',
    timeOfDay: '09:53',
    timeZone: 'UTC',
    dayOfWeek: 1,
    dayOfMonth: 1,
    notifyOnlyOnChanges: false,
    notifyEmails: ['ana@cliente.com'],
    notifyClientUsers: false,
    scope: { all: false, thirdPartyTypes: [], sectors: [], countries: [], riskLevels: ['High'], personTypes: [] },
    scopeLabel: 'Nivel de riesgo: Alto',
    suppliersInScope: 4,
    emailEnabled: true,
    emailStatus: 'Ready',
    emailMissingSettings: [] as string[],
    nextRunAt: '2026-02-02T03:00:00Z',
    lastRunAt: null,
    createdAt: '2026-01-01T00:00:00Z',
    updatedAt: null,
  };
  const run = {
    id: 'r1',
    trigger: 'Scheduled',
    status: 'Completed',
    scheduledFor: null,
    startedAt: '2026-01-26T03:00:00Z',
    completedAt: '2026-01-26T03:10:00Z',
    suppliersTotal: 3,
    suppliersNewFindings: 1,
    suppliersChanged: 0,
    suppliersUnchanged: 2,
    suppliersBaseline: 0,
    suppliersFailed: 0,
    errorCode: null,
    emailsTotal: 2,
    emailsSent: 2,
    emailsPending: 0,
    emailsFailed: 0,
  };
  const page = (content: unknown[]) => ({
    content,
    page: {
      number: 0,
      size: 10,
      totalElements: content.length,
      totalPages: 1,
      first: true,
      last: true,
    },
  });
  const settle = async (fixture: { detectChanges(): void }) => {
    await new Promise((resolve) => setTimeout(resolve));
    fixture.detectChanges();
  };

  const flushSchedules = (content: unknown[]) =>
    controller
      .match((r) => r.url === '/api/v1/monitoring/schedules' && r.method === 'GET')
      .forEach((r) => r.flush(page(content)));
  const button = (root: HTMLElement, text: string) =>
    [...root.querySelectorAll<HTMLButtonElement>('button')].find((b) => b.textContent!.includes(text))!;

  const render = async (saved: Record<string, unknown> = {}, role: string | null = null) => {
    if (role) {
      TestBed.inject(AuthService).me.set({ role } as never);
    }
    const fixture = TestBed.createComponent(MonitoringPage);
    fixture.detectChanges();
    controller.expectOne((r) => r.url === '/api/v1/monitoring/runs').flush(page([run]));
    flushSchedules([{ ...schedule, ...saved }]);
    await settle(fixture);
    return fixture;
  };

  it('lista las programaciones y el historial con su columna de programación', async () => {
    const fixture = await render();
    const root = fixture.nativeElement as HTMLElement;
    expect(root.textContent).toContain('Críticos');
    expect(root.textContent).toContain('Nivel de riesgo: Alto');
    expect(root.textContent).toContain('Cada semana, el lunes a las 09:53 (UTC)');
    expect(root.textContent).toContain('Programación');
    expect(root.querySelectorAll('ui-pager').length).toBe(2);
    expect(root.querySelector('ui-search-box')).not.toBeNull();
    await expectNoA11yViolations(fixture);
  });

  it('el enlace del correo (?corrida=) abre los cambios de esa revisión', async () => {
    const router = TestBed.inject(Router);
    await router.navigateByUrl('/?corrida=r9&cliente=demo');

    const fixture = await render();
    controller.expectOne('/api/v1/monitoring/runs/r9').flush({ ...run, id: 'r9' });
    await settle(fixture);
    controller
      .expectOne((r) => r.url === '/api/v1/monitoring/runs/r9/changes')
      .flush(page([]));
    await settle(fixture);
    expect((fixture.nativeElement as HTMLElement).querySelector('#changes-title')).not.toBeNull();
    expect(router.url).toBe('/');
  });

  it('el rol Client solo ve la lista, sin crear, editar ni eliminar', async () => {
    const fixture = await render({}, 'Client');
    const root = fixture.nativeElement as HTMLElement;
    expect(root.textContent).not.toContain('Nueva programación');
    expect(root.querySelector('[aria-label="Editar Críticos"]')).toBeNull();
    expect(root.querySelector('[aria-label="Eliminar Críticos"]')).toBeNull();
    expect(root.querySelector('[aria-label="Revisar ahora Críticos"]')).not.toBeNull();
    expect(root.querySelector<HTMLButtonElement>('button[role=switch]')!.disabled).toBe(true);
  });

  it('crea una programación con el correo de quien la crea y valida el nombre', async () => {
    TestBed.inject(AuthService).me.set({ role: 'Admin', email: 'yo@ey.com' } as never);
    const fixture = await render();
    const root = fixture.nativeElement as HTMLElement;
    button(root, 'Nueva programación').click();
    await settle(fixture);
    expect(root.textContent).toContain('yo@ey.com');
    expect(root.textContent).toContain('se envía un correo');
    root.querySelector('form')!.dispatchEvent(new Event('submit'));
    await settle(fixture);
    expect(root.textContent).toContain('Escribe un nombre');
    controller.expectNone((r) => r.method === 'POST');
    const name = root.querySelector<HTMLInputElement>('#sch-name')!;
    name.value = 'Resto';
    name.dispatchEvent(new Event('input'));
    root.querySelector('form')!.dispatchEvent(new Event('submit'));
    await settle(fixture);
    const req = controller.expectOne('/api/v1/monitoring/schedules');
    expect(req.request.method).toBe('POST');
    expect(req.request.body.name).toBe('Resto');
    expect(req.request.body.notifyOnlyOnChanges).toBe(false);
    expect(req.request.body.notifyEmails).toEqual(['yo@ey.com']);
    expect(req.request.body.scope.all).toBe(true);
    req.flush({ ...schedule, name: 'Resto' });
    await settle(fixture);
    flushSchedules([schedule]);
    await settle(fixture);
    expect(root.querySelector('ui-dialog')).toBeNull();
    expect(root.textContent).toContain('Guardamos la programación');
  });

  it('muestra el error cuando el nombre ya existe', async () => {
    const fixture = await render();
    const root = fixture.nativeElement as HTMLElement;
    button(root, 'Nueva programación').click();
    await settle(fixture);
    const name = root.querySelector<HTMLInputElement>('#sch-name')!;
    name.value = 'Críticos';
    name.dispatchEvent(new Event('input'));
    root.querySelector('form')!.dispatchEvent(new Event('submit'));
    await settle(fixture);
    controller
      .expectOne('/api/v1/monitoring/schedules')
      .flush({ code: 'SCHEDULE_NAME_TAKEN', message: 'x' }, { status: 409, statusText: 'Conflict' });
    await settle(fixture);
    expect(root.querySelector('ui-dialog app-error-banner')).not.toBeNull();
    expect(ERROR_MESSAGES['SCHEDULE_NAME_TAKEN']).toBeTruthy();
    expect(ERROR_MESSAGES['SCHEDULE_LIMIT_REACHED']).toBeTruthy();
    expect(ERROR_MESSAGES['SCHEDULE_NOT_FOUND']).toBeTruthy();
  });

  it('activa o desactiva una programación al instante, sin pedir confirmación', async () => {
    const fixture = await render();
    const root = fixture.nativeElement as HTMLElement;
    const toggle = root.querySelector<HTMLButtonElement>('button[role=switch]')!;
    toggle.click();
    await settle(fixture);
    expect(root.textContent).not.toContain('Confirmar');
    const req = controller.expectOne('/api/v1/monitoring/schedules/sc-1');
    expect(req.request.method).toBe('PUT');
    expect(req.request.body.enabled).toBe(false);
    expect(req.request.body.scope.riskLevels).toEqual(['High']);
    expect(toggle.disabled).toBe(true);
    req.flush({ ...schedule, enabled: false });
  });

  it('elimina una programación tras confirmar', async () => {
    const ask = vi
      .spyOn(TestBed.inject(ConfirmService), 'ask')
      .mockResolvedValueOnce(false)
      .mockResolvedValueOnce(true);
    const fixture = await render();
    const root = fixture.nativeElement as HTMLElement;
    const remove = root.querySelector<HTMLButtonElement>('button[aria-label="Eliminar Críticos"]')!;
    remove.click();
    await settle(fixture);
    expect(ask).toHaveBeenCalledWith(
      expect.objectContaining({ confirmLabel: 'Eliminar programación' }),
    );
    controller.expectNone((r) => r.method === 'DELETE');
    remove.click();
    await settle(fixture);
    const req = controller.expectOne('/api/v1/monitoring/schedules/sc-1');
    expect(req.request.method).toBe('DELETE');
    req.flush(null);
  });

  it('revisa ahora una programación', async () => {
    const fixture = await render();
    const root = fixture.nativeElement as HTMLElement;
    root.querySelector<HTMLButtonElement>('button[aria-label="Revisar ahora Críticos"]')!.click();
    const req = controller.expectOne('/api/v1/monitoring/schedules/sc-1/run');
    expect(req.request.method).toBe('POST');
    req.flush({ ...run, scheduleId: 'sc-1', scheduleName: 'Críticos' });
  });

  it('filtra el historial por programación y muestra «Manual» sin programación', async () => {
    const fixture = await render();
    const root = fixture.nativeElement as HTMLElement;
    expect([...root.querySelectorAll('tbody')].at(-1)!.textContent).toContain('Manual');
    const select = root.querySelector<HTMLSelectElement>('#runs-schedule')!;
    select.value = 'sc-1';
    select.dispatchEvent(new Event('change'));
    await settle(fixture);
    const req = controller.expectOne((r) => r.url === '/api/v1/monitoring/runs');
    expect(req.request.params.get('scheduleId')).toBe('sc-1');
    req.flush(page([]));
  });

  it('explica qué falta para enviar correo', async () => {
    const fixture = await render({
      emailEnabled: false,
      emailStatus: 'MissingApiKey',
      emailMissingSettings: ['Radar__Email__SendGridApiKey'],
    });
    expect((fixture.nativeElement as HTMLElement).textContent).toContain('Radar__Email__SendGridApiKey');
  });

  it('muestra el error cuando la revisión manual es demasiado pronto', async () => {
    const fixture = await render();
    const root = fixture.nativeElement as HTMLElement;
    button(root, 'Revisar ahora').click();
    const req = controller.expectOne((r) => r.url === '/api/v1/monitoring/runs' && r.method === 'POST');
    req.flush(
      { code: 'MONITORING_RUN_TOO_SOON', message: 'x' },
      { status: 429, statusText: 'Too Many Requests' },
    );
    await settle(fixture);
    expect(root.querySelector('app-error-banner')).not.toBeNull();
    expect(ERROR_MESSAGES['MONITORING_RUN_TOO_SOON']).toBeTruthy();
  });

  it('detalla los proveedores con cambios de una revisión', async () => {
    const fixture = await render();
    const root = fixture.nativeElement as HTMLElement;
    expect(root.querySelector('app-monitoring-runs ui-row-actions')).toBeNull();
    root
      .querySelector<HTMLButtonElement>('button[aria-label^="Ver proveedores de la revisión"]')!
      .click();
    await settle(fixture);
    controller
      .expectOne((r) => r.url === '/api/v1/monitoring/runs/r1/changes')
      .flush(
        page([
          {
            supplierId: 's1',
            supplierName: 'Acme SAC',
            kind: 'NewFindings',
            screeningId: 'sc1',
            previousScreeningId: null,
            previousRiskLevel: 'None',
            riskLevel: 'High',
            newCount: 2,
            resolvedCount: 0,
            severityIncreasedCount: 0,
            errorCode: 'COVERAGE_NOT_COMPARABLE',
          },
          {
            supplierId: 's2',
            supplierName: 'Empresa de prueba',
            kind: 'Baseline',
            screeningId: 'sc2',
            previousScreeningId: 'sc0',
            previousRiskLevel: 'High',
            riskLevel: 'None',
            newCount: 0,
            resolvedCount: 0,
            severityIncreasedCount: 0,
            errorCode: 'COVERAGE_NOT_COMPARABLE',
          },
          {
            supplierId: 's3',
            supplierName: 'Empresa de prueba',
            kind: 'Baseline',
            screeningId: 'sc3',
            previousScreeningId: 'sc0',
            previousRiskLevel: 'High',
            riskLevel: 'None',
            newCount: 0,
            resolvedCount: 0,
            severityIncreasedCount: 0,
            errorCode: 'UNVERIFIED_CANDIDATE_MISSING',
          },
        ]),
      );
    await settle(fixture);
    expect(root.textContent).toContain('Acme SAC');
    expect(root.textContent).toContain('Cobertura no comparable');
    expect(root.textContent).toContain('Nueva referencia');
    expect(root.textContent).toContain('Revisar identidad');
    expect(root.textContent).toContain('Queda fuera de los cierres');
    expect(root.querySelector('a[href="/busquedas/sc2"]')?.closest('tr')?.cells[5].textContent).toContain('—');
    expect(root.querySelector('a[href="/busquedas/sc1"]')).not.toBeNull();
    await expectNoA11yViolations(fixture);
  });
});
