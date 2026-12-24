import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { expectNoA11yViolations } from '../../../testing/a11y';
import { stubLocalStorage } from '../../../testing/storage';
import { DeliveriesTable } from './deliveries-table';
import { NotificationsPage } from './notifications-page';

describe('NotificationsPage', () => {
  let controller: HttpTestingController;

  beforeEach(() => {
    stubLocalStorage();
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])],
    });
    controller = TestBed.inject(HttpTestingController);
  });

  afterEach(() => vi.unstubAllGlobals());

  const notification = (
    id: string,
    readAt: string | null,
    data: Record<string, unknown> = {},
    archivedAt: string | null = null,
  ) => ({
    id,
    type: 'monitoring.run.completed',
    data: {
      runId: 'r1',
      trigger: 'Scheduled',
      scheduleName: 'Semanal',
      suppliersTotal: 3,
      suppliersNewFindings: 0,
      suppliersChanged: 1,
      suppliersUnchanged: 2,
      suppliersBaseline: 0,
      suppliersFailed: 0,
      suppliers: [
        {
          supplierId: 's1',
          name: 'Acme SAC',
          kind: 'Changed',
          previousRiskLevel: 'Medium',
          riskLevel: 'High',
          newCount: 2,
          resolvedCount: 0,
          severityIncreasedCount: 0,
          screeningId: 'sc1',
        },
      ],
      ...data,
    },
    link: '/monitoring/runs/r1',
    createdAt: '2026-01-26T03:10:00Z',
    readAt,
    archivedAt,
  });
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
  const list = (unread = false, archived = false) =>
    controller.expectOne(
      (r) =>
        r.url === '/api/v1/notifications' &&
        (r.params.get('unread') === 'true') === unread &&
        (r.params.get('archived') === 'true') === archived,
    );
  const unreadCount = (count: number) =>
    controller.expectOne('/api/v1/notifications/unread-count').flush({ count });
  const button = (root: HTMLElement, text: string) =>
    [...root.querySelectorAll<HTMLButtonElement>('button')].find((b) =>
      b.textContent!.includes(text),
    )!;

  it('cuenta qué terceros cambiaron, con su riesgo y dónde verlo', async () => {
    const fixture = TestBed.createComponent(NotificationsPage);
    fixture.detectChanges();
    unreadCount(1);
    list().flush(
      page([
        notification('n1', null),
        notification('n2', '2026-01-27T00:00:00Z', {
          trigger: 'Manual',
          suppliersChanged: 0,
          suppliersFailed: 1,
          suppliers: [],
        }),
      ]),
    );
    await settle(fixture);
    const root = fixture.nativeElement as HTMLElement;
    const [changed, quiet] = [...root.querySelectorAll<HTMLElement>('.feed > li')];
    expect(changed.textContent).toContain('1 tercero con novedades');
    expect(changed.textContent).toContain('Nueva');
    expect(changed.textContent).toContain('Revisión programada «Semanal»');
    expect(changed.textContent).toContain('3 terceros revisados');
    expect(changed.textContent).toMatch(/Riesgo medio\s*pasó a\s*Riesgo alto/);
    expect(changed.textContent).toContain('2 hallazgos nuevos');
    expect(changed.textContent).toContain('2 sin cambios');
    expect(changed.querySelector('a.who')!.getAttribute('href')).toBe('/busquedas/sc1');
    expect(changed.querySelector('.item-actions a')!.getAttribute('href')).toBe(
      '/monitoreo?corrida=r1',
    );
    expect(quiet.textContent).toContain('Revisión terminada sin novedades');
    expect(quiet.textContent).toContain('Revisión manual');
    expect(quiet.textContent).toContain('1 no se pudo revisar');
    expect(quiet.textContent).not.toContain('Nueva');
    expect(button(root, 'Sin leer').textContent).toContain('1');
    await expectNoA11yViolations(fixture);

    button(changed, 'Marcar como leída').click();
    const read = controller.expectOne('/api/v1/notifications/n1/read');
    expect(read.request.method).toBe('POST');
    read.flush({ updated: 1 });
    await settle(fixture);
    unreadCount(0);
    list().flush(page([]));
    await settle(fixture);
    expect(button(root, 'Marcar todas').disabled).toBe(true);
    expect(root.textContent).toContain('Aún no hay notificaciones');
    expect(root.querySelector('ui-empty-state a')!.getAttribute('href')).toBe('/monitoreo');
  });

  it('marca todas como leídas solo cuando hay alguna sin leer', async () => {
    const fixture = TestBed.createComponent(NotificationsPage);
    fixture.detectChanges();
    unreadCount(2);
    list().flush(page([notification('n1', null)]));
    await settle(fixture);
    const root = fixture.nativeElement as HTMLElement;
    const all = button(root, 'Marcar todas');
    expect(all.disabled).toBe(false);
    all.click();
    controller.expectOne('/api/v1/notifications/read-all').flush({ updated: 2 });
    await settle(fixture);
    unreadCount(0);
    list().flush(page([]));
    await settle(fixture);
    expect(button(root, 'Marcar todas').disabled).toBe(true);
  });

  it('muestra solo las sin leer y avisa cuando no queda ninguna', async () => {
    const fixture = TestBed.createComponent(NotificationsPage);
    fixture.detectChanges();
    unreadCount(0);
    list().flush(page([]));
    await settle(fixture);
    const root = fixture.nativeElement as HTMLElement;
    const onlyUnread = button(root, 'Sin leer');
    onlyUnread.click();
    fixture.detectChanges();
    expect(onlyUnread.getAttribute('aria-pressed')).toBe('true');
    unreadCount(0);
    list(true).flush(page([]));
    await settle(fixture);
    expect(root.textContent).toContain('Estás al día');
    await expectNoA11yViolations(fixture);

    button(root, 'Ver todas').click();
    unreadCount(0);
    list(false).flush(page([]));
  });

  it('archiva desde la bandeja y devuelve desde Archivadas, para todo el equipo', async () => {
    const fixture = TestBed.createComponent(NotificationsPage);
    fixture.detectChanges();
    unreadCount(0);
    list().flush(page([notification('n1', '2026-01-27T00:00:00Z')]));
    await settle(fixture);
    const root = fixture.nativeElement as HTMLElement;

    button(root, 'Archivar').click();
    const archive = controller.expectOne('/api/v1/notifications/n1/archive');
    expect(archive.request.method).toBe('POST');
    archive.flush(notification('n1', '2026-01-27T00:00:00Z', {}, '2026-01-28T00:00:00Z'));
    await settle(fixture);
    unreadCount(0);
    list().flush(page([]));
    await settle(fixture);
    expect(root.querySelector('[role="status"]')!.textContent).toContain('archivada');

    const archived = button(root, 'Archivadas');
    archived.click();
    fixture.detectChanges();
    expect(archived.getAttribute('aria-pressed')).toBe('true');
    unreadCount(0);
    list(false, true).flush(
      page([notification('n1', '2026-01-27T00:00:00Z', {}, '2026-01-28T00:00:00Z')]),
    );
    await settle(fixture);
    expect(button(root, 'Archivar')).toBeUndefined();
    await expectNoA11yViolations(fixture);

    button(root, 'Devolver a la bandeja').click();
    controller.expectOne('/api/v1/notifications/n1/unarchive').flush(notification('n1', null));
    await settle(fixture);
    unreadCount(0);
    list(false, true).flush(page([]));
    await settle(fixture);
    expect(root.textContent).toContain('No hay notificaciones archivadas');
    expect(root.querySelector('[role="status"]')!.textContent).toContain('devuelta a la bandeja');
  });
});
describe('DeliveriesTable', () => {
  it('lista la trazabilidad de envíos con su adjunto y filtra por fecha', async () => {
    stubLocalStorage();
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])],
    });
    const controller = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(DeliveriesTable);
    fixture.detectChanges();
    controller
      .expectOne((r) => r.url === '/api/v1/notifications/deliveries')
      .flush({
        content: [
          {
            id: 'd1',
            createdAt: '2026-12-01T10:00:00Z',
            sentAt: '2026-12-01T10:01:00Z',
            recipient: 'ana@cliente.test',
            channel: 'Email',
            status: 'Sent',
            subject: 'Radar: resumen',
            monitoringRunId: 'r1',
            attachmentName: 'cambios.xlsx',
            attempts: 1,
          },
        ],
        page: { number: 0, size: 10, totalElements: 1, totalPages: 1, first: true, last: true },
      });
    await new Promise((resolve) => setTimeout(resolve));
    fixture.detectChanges();
    const root = fixture.nativeElement as HTMLElement;
    expect(root.querySelectorAll('tbody tr').length).toBe(1);
    expect(root.textContent).toContain('cambios.xlsx');
    expect(root.textContent).toContain('Enviado');
    expect(root.textContent).not.toContain('Canal');
    await expectNoA11yViolations(fixture);

    root.querySelector<HTMLButtonElement>('.filter-trigger')!.click();
    fixture.detectChanges();
    const from = document.querySelector<HTMLInputElement>('#d-from')!;
    from.value = '2026-12-01';
    from.dispatchEvent(new Event('change'));
    const filtered = controller.expectOne((r) => r.url === '/api/v1/notifications/deliveries');
    expect(filtered.request.params.get('from')).toBe('2026-12-01T00:00:00Z');
    filtered.flush({
      content: [],
      page: { number: 0, size: 10, totalElements: 0, totalPages: 0, first: true, last: true },
    });
    vi.unstubAllGlobals();
  });
});
