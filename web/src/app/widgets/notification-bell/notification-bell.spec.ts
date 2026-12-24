import { Component, input } from '@angular/core';
import { type ComponentFixture, TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { RadarApi } from '../../core/api/radar-api';
import { UnreadNotifications } from '../../core/notifications/unread-notifications';
import { TenantService } from '../../core/tenant/tenant.service';
import { expectNoA11yViolations } from '../../../testing/a11y';
import { stubLocalStorage } from '../../../testing/storage';
import { NotificationBell } from './notification-bell';

@Component({ template: '' })
class Blank {}

@Component({
  imports: [NotificationBell],
  template: `<button type="button" appNotificationBell [rail]="rail()">Campana</button>`,
})
class Host {
  readonly rail = input(false);
}

const run = (id: string, readAt: string | null, archivedAt: string | null = null) => ({
  id,
  type: 'monitoring.run.completed',
  data: { runId: `run-${id}`, suppliersChanged: 2 },
  link: null,
  createdAt: '2026-01-26T03:10:00Z',
  readAt,
  archivedAt,
});
const mail = (id: string, status: string, monitoringRunId: string | null) => ({
  id,
  createdAt: '2026-01-26T03:10:00Z',
  sentAt: status === 'Sent' ? '2026-01-26T03:11:00Z' : null,
  recipient: 'equipo@cliente.com',
  channel: 'email',
  status,
  subject: `Resumen de monitoreo ${id}`,
  monitoringRunId,
  attachmentName: null,
  attempts: 1,
});
const page = (content: unknown[]) => ({
  content,
  page: {
    number: 0,
    size: 8,
    totalElements: content.length,
    totalPages: 1,
    first: true,
    last: true,
  },
});

interface Options {
  list?: () => Promise<unknown>;
  archived?: () => Promise<unknown>;
  deliveries?: () => Promise<unknown>;
  unread?: number;
  rail?: boolean;
}

function render(options: Options = {}) {
  const api = {
    notifications: vi.fn((_page: number, _size: number, filter: string) =>
      filter === 'archived'
        ? (
            options.archived ??
            (() => Promise.resolve(page([run('z', '2026-01-27', '2026-01-28')])))
          )()
        : (
            options.list ?? (() => Promise.resolve(page([run('a', null), run('b', '2026-01-27')])))
          )(),
    ),
    unreadNotifications: vi.fn(() => Promise.resolve(options.unread ?? 1)),
    markNotificationRead: vi.fn(() => Promise.resolve({ updated: 1 })),
    markAllNotificationsRead: vi.fn(() => Promise.resolve({ updated: 1 })),
    archiveNotification: vi.fn((id: string) =>
      Promise.resolve(run(id, '2026-01-28', '2026-01-28')),
    ),
    unarchiveNotification: vi.fn((id: string) => Promise.resolve(run(id, '2026-01-28'))),
    emailDeliveries: vi.fn(
      options.deliveries ??
        (() => Promise.resolve(page([mail('m1', 'Sent', 'run-9'), mail('m2', 'Failed', null)]))),
    ),
  };
  TestBed.configureTestingModule({
    providers: [
      provideRouter([
        { path: 'monitoreo', component: Blank },
        { path: 'notificaciones', component: Blank },
      ]),
      { provide: RadarApi, useValue: api },
    ],
  });
  TestBed.inject(TenantService).current.set('demo-a');
  TestBed.inject(UnreadNotifications).count.set(options.unread ?? 1);
  const fixture = TestBed.createComponent(Host);
  fixture.componentRef.setInput('rail', options.rail ?? false);
  document.body.appendChild(fixture.nativeElement);
  fixture.detectChanges();
  const bell = (fixture.nativeElement as HTMLElement).querySelector<HTMLButtonElement>('button')!;
  return { fixture, bell, api };
}

async function settle(fixture: ComponentFixture<unknown>): Promise<void> {
  fixture.detectChanges();
  await fixture.whenStable();
  await new Promise((resolve) => setTimeout(resolve));
  fixture.detectChanges();
}

async function open(fixture: ComponentFixture<unknown>, bell: HTMLButtonElement) {
  bell.click();
  await settle(fixture);
  return document.querySelector<HTMLElement>('[role="dialog"]')!;
}

const tabs = (panel: HTMLElement) => [...panel.querySelectorAll<HTMLButtonElement>('[role="tab"]')];
const tabPanel = (panel: HTMLElement) => panel.querySelector<HTMLElement>('[role="tabpanel"]')!;
const button = (panel: HTMLElement, text: string) =>
  [...panel.querySelectorAll<HTMLButtonElement>('button')].find((b) =>
    b.textContent?.includes(text),
  );
const press = (target: HTMLElement, key: string) =>
  target.dispatchEvent(new KeyboardEvent('keydown', { key, bubbles: true, cancelable: true }));

describe('NotificationBell', () => {
  let cleanup: (() => void) | null = null;

  beforeEach(() => stubLocalStorage());

  afterEach(() => {
    cleanup?.();
    cleanup = null;
    vi.unstubAllGlobals();
  });

  function track(fixture: ComponentFixture<unknown>) {
    cleanup = () => {
      fixture.destroy();
      fixture.nativeElement.remove();
    };
  }

  it('el nombre accesible cuenta las no leídas y el punto solo aparece si hay alguna', () => {
    const { fixture, bell, api } = render({ unread: 3 });
    track(fixture);

    expect(bell.getAttribute('aria-label')).toBe('Notificaciones, 3 sin leer');
    expect(bell.hasAttribute('data-unread')).toBe(true);

    TestBed.inject(UnreadNotifications).count.set(0);
    fixture.detectChanges();

    expect(bell.getAttribute('aria-label')).toBe('Notificaciones');
    expect(bell.hasAttribute('data-unread')).toBe(false);
    // The bell polls the count itself now that the sidebar has no Notificaciones entry.
    expect(api.unreadNotifications).toHaveBeenCalled();
    // The panel is lazy: nothing is rendered nor requested until the bell is opened.
    expect(document.querySelector('[role="dialog"]')).toBeNull();
    expect(api.notifications).not.toHaveBeenCalled();
  });

  it('abre la Bandeja con las últimas notificaciones, marca las no leídas y Escape devuelve el foco', async () => {
    const { fixture, bell, api } = render();
    track(fixture);
    const panel = await open(fixture, bell);
    const items = [...tabPanel(panel).querySelectorAll<HTMLElement>('li')];

    expect(api.notifications).toHaveBeenCalledWith(0, 8, 'inbox');
    expect(api.notifications).not.toHaveBeenCalledWith(0, 8, 'archived');
    expect(api.emailDeliveries).not.toHaveBeenCalled();
    expect(bell.getAttribute('aria-expanded')).toBe('true');
    expect(panel.getAttribute('aria-labelledby')).toBe('notificaciones-titulo');
    expect(document.activeElement).toBe(tabs(panel)[0]);
    expect(items.length).toBe(2);
    expect(items[0].classList).toContain('unread');
    expect(items[0].textContent).toContain('2 terceros con novedades');
    expect(items[0].textContent).toContain('sin leer');
    expect(items[1].classList).not.toContain('unread');
    // Only unread notifications offer to be marked read; every one can be archived.
    expect(items[0].querySelector('[aria-label="Marcar como leída"]')).not.toBeNull();
    expect(items[1].querySelector('[aria-label="Marcar como leída"]')).toBeNull();
    expect(items.every((item) => item.querySelector('[aria-label="Archivar"]'))).toBe(true);
    await expectNoA11yViolations(fixture);

    const focus = vi.spyOn(bell, 'focus');
    press(panel, 'Escape');
    fixture.detectChanges();

    expect(bell.getAttribute('aria-expanded')).toBe('false');
    expect(document.querySelector('[role="dialog"]')).toBeNull();
    expect(focus).toHaveBeenCalled();
  });

  it('las pestañas se recorren con flechas, Inicio y Fin, con tabindex itinerante', async () => {
    const { fixture, bell } = render();
    track(fixture);
    const panel = await open(fixture, bell);
    const [inbox, email, archive] = tabs(panel);

    expect(panel.querySelector('[role="tablist"]')).not.toBeNull();
    expect(inbox.textContent).toContain('Bandeja');
    expect(email.textContent).toContain('Correo');
    expect(archive.textContent).toContain('Archivo');
    expect(inbox.getAttribute('aria-selected')).toBe('true');
    expect([inbox.tabIndex, email.tabIndex, archive.tabIndex]).toEqual([0, -1, -1]);
    expect(tabPanel(panel).getAttribute('aria-labelledby')).toBe(inbox.id);

    press(inbox, 'ArrowRight');
    await settle(fixture);
    expect(document.activeElement).toBe(email);
    expect(email.getAttribute('aria-selected')).toBe('true');
    expect([inbox.tabIndex, email.tabIndex, archive.tabIndex]).toEqual([-1, 0, -1]);
    expect(tabPanel(panel).getAttribute('aria-labelledby')).toBe(email.id);

    press(email, 'ArrowRight');
    await settle(fixture);
    expect(document.activeElement).toBe(archive);

    press(archive, 'ArrowRight');
    await settle(fixture);
    expect(document.activeElement).toBe(inbox);

    press(inbox, 'ArrowLeft');
    await settle(fixture);
    expect(document.activeElement).toBe(archive);

    press(archive, 'Home');
    await settle(fixture);
    expect(document.activeElement).toBe(inbox);

    press(inbox, 'End');
    await settle(fixture);
    expect(document.activeElement).toBe(archive);

    press(archive, 'Home');
    await settle(fixture);
    expect(document.activeElement).toBe(inbox);
    expect(inbox.getAttribute('aria-selected')).toBe('true');
  });

  it('Correo carga los envíos solo al abrirla por primera vez y enlaza cada uno a su revisión', async () => {
    const { fixture, bell, api } = render();
    track(fixture);
    const panel = await open(fixture, bell);
    const [inbox, email] = tabs(panel);

    email.click();
    await settle(fixture);
    const rows = [...tabPanel(panel).querySelectorAll<HTMLElement>('li')];

    expect(api.emailDeliveries).toHaveBeenCalledWith(0, 8, null, null);
    expect(rows.length).toBe(2);
    expect(rows[0].textContent).toContain('Resumen de monitoreo m1');
    expect(rows[0].textContent).toContain('equipo@cliente.com');
    expect(rows[0].textContent).toContain('Enviado');
    expect(rows[0].querySelector('a')!.getAttribute('href')).toBe('/monitoreo?corrida=run-9');
    expect(rows[1].textContent).toContain('No enviado');
    expect(rows[1].querySelector('a')).toBeNull();
    // Marking all read belongs to the inbox only.
    expect(button(panel, 'Marcar todo como leído')).toBeUndefined();
    await expectNoA11yViolations(fixture);

    inbox.click();
    await settle(fixture);
    email.click();
    await settle(fixture);
    expect(api.emailDeliveries).toHaveBeenCalledTimes(1);
  });

  it('Correo muestra su estado vacío y su error con reintento', async () => {
    let fail = true;
    const { fixture, bell, api } = render({
      deliveries: () => (fail ? Promise.reject(new Error('offline')) : Promise.resolve(page([]))),
    });
    track(fixture);
    const panel = await open(fixture, bell);

    tabs(panel)[1].click();
    await settle(fixture);
    expect(tabPanel(panel).querySelector('[role="alert"]')?.textContent).toContain(
      'No pudimos cargar los correos',
    );

    fail = false;
    button(panel, 'Reintentar')!.click();
    await settle(fixture);
    expect(api.emailDeliveries).toHaveBeenCalledTimes(2);
    expect(tabPanel(panel).textContent).toContain('Sin correos enviados');
  });

  it('cerrar y volver a abrir el panel empieza de nuevo en la Bandeja', async () => {
    const { fixture, bell } = render();
    track(fixture);
    let panel = await open(fixture, bell);
    tabs(panel)[1].click();
    await settle(fixture);

    bell.click();
    fixture.detectChanges();
    panel = await open(fixture, bell);

    expect(tabs(panel)[0].getAttribute('aria-selected')).toBe('true');
  });

  it('un clic fuera cierra el panel', async () => {
    const { fixture, bell } = render();
    track(fixture);
    await open(fixture, bell);

    document.body.dispatchEvent(new Event('pointerdown', { bubbles: true }));
    fixture.detectChanges();

    expect(document.querySelector('[role="dialog"]')).toBeNull();
  });

  it('cambiar de cliente cierra el panel para no mezclar sus notificaciones', async () => {
    const { fixture, bell } = render();
    track(fixture);
    expect(await open(fixture, bell)).not.toBeNull();

    TestBed.inject(TenantService).current.set('otro-cliente');
    await settle(fixture);

    expect(document.querySelector('[role="dialog"]')).toBeNull();
    expect(bell.getAttribute('aria-expanded')).toBe('false');
  });

  it('al elegir un aviso lo marca como leído y abre su revisión en Monitoreo', async () => {
    const { fixture, bell, api } = render();
    track(fixture);
    const panel = await open(fixture, bell);
    api.unreadNotifications.mockClear();

    panel.querySelector<HTMLButtonElement>('li .go')!.click();
    await settle(fixture);

    expect(api.markNotificationRead).toHaveBeenCalledWith('a');
    expect(api.unreadNotifications).toHaveBeenCalled();
    expect(TestBed.inject(Router).url).toBe('/monitoreo?corrida=run-a');
    expect(document.querySelector('[role="dialog"]')).toBeNull();
  });

  it('«Marcar como leída» de un aviso lo marca sin navegar y deja el foco en el aviso', async () => {
    const { fixture, bell, api } = render();
    track(fixture);
    const panel = await open(fixture, bell);
    const first = tabPanel(panel).querySelector<HTMLElement>('li')!;
    api.unreadNotifications.mockClear();

    first.querySelector<HTMLButtonElement>('[aria-label="Marcar como leída"]')!.click();
    await settle(fixture);

    expect(api.markNotificationRead).toHaveBeenCalledWith('a');
    expect(api.unreadNotifications).toHaveBeenCalled();
    expect(TestBed.inject(Router).url).toBe('/');
    expect(first.classList).not.toContain('unread');
    expect(first.querySelector('[aria-label="Marcar como leída"]')).toBeNull();
    expect(document.activeElement).toBe(first.querySelector('.go'));
    expect(panel.querySelector('[role="status"]')?.textContent).toContain('marcada como leída');
  });

  it('Marcar todo como leído avisa que afecta al equipo y recarga la lista y el contador', async () => {
    const { fixture, bell, api } = render();
    track(fixture);
    const panel = await open(fixture, bell);
    const markAll = button(panel, 'Marcar todo como leído')!;
    const note = document.getElementById(markAll.getAttribute('aria-describedby')!);
    api.unreadNotifications.mockClear();

    expect(note?.textContent).toContain('todo el equipo');

    markAll.click();
    await settle(fixture);

    expect(api.markAllNotificationsRead).toHaveBeenCalled();
    expect(api.notifications).toHaveBeenCalledTimes(2);
    expect(api.unreadNotifications).toHaveBeenCalled();
    expect(panel.querySelector('[role="status"]')?.textContent).toContain('marcadas como leídas');
  });

  it('Archivo carga las archivadas solo al abrirla por primera vez y permite devolverlas a la Bandeja', async () => {
    const { fixture, bell, api } = render();
    track(fixture);
    const panel = await open(fixture, bell);
    const archive = tabs(panel)[2];

    archive.click();
    await settle(fixture);
    const row = tabPanel(panel).querySelector<HTMLElement>('li')!;

    expect(api.notifications).toHaveBeenCalledWith(0, 8, 'archived');
    expect(row.querySelector('[aria-label="Archivar"]')).toBeNull();
    expect(button(panel, 'Marcar todo como leído')).toBeUndefined();
    expect(panel.querySelector('.shared')?.textContent).toContain('todo el equipo');
    await expectNoA11yViolations(fixture);

    api.notifications.mockClear();
    row.querySelector<HTMLButtonElement>('[aria-label="Devolver a la bandeja"]')!.click();
    await settle(fixture);

    expect(api.unarchiveNotification).toHaveBeenCalledWith('z');
    // Both lists reload: the inbox gets the notification back and the archive fills its gap.
    expect(api.notifications).toHaveBeenCalledWith(0, 8, 'inbox');
    expect(api.notifications).toHaveBeenCalledWith(0, 8, 'archived');
    expect(panel.querySelector('[role="status"]')?.textContent).toContain('devuelta a la bandeja');

    tabs(panel)[0].click();
    await settle(fixture);
    archive.click();
    await settle(fixture);
    expect(api.notifications).toHaveBeenCalledTimes(2);
  });

  it('«Archivar» saca el aviso de la Bandeja, actualiza el contador y deja el foco en el siguiente', async () => {
    let archived = false;
    const { fixture, bell, api } = render({
      list: () =>
        Promise.resolve(
          page(archived ? [run('b', '2026-01-27')] : [run('a', null), run('b', '2026-01-27')]),
        ),
    });
    track(fixture);
    const panel = await open(fixture, bell);
    const [first, second] = [...tabPanel(panel).querySelectorAll<HTMLElement>('li')];
    api.unreadNotifications.mockClear();
    api.archiveNotification.mockImplementation((id: string) => {
      archived = true;
      return Promise.resolve(run(id, '2026-01-28', '2026-01-28'));
    });

    first.querySelector<HTMLButtonElement>('[aria-label="Archivar"]')!.click();
    await settle(fixture);

    expect(api.archiveNotification).toHaveBeenCalledWith('a');
    expect(api.unreadNotifications).toHaveBeenCalled();
    // The archive tab was never opened, so it is not fetched yet.
    expect(api.notifications).not.toHaveBeenCalledWith(0, 8, 'archived');
    expect(tabPanel(panel).querySelectorAll('li').length).toBe(1);
    expect(document.activeElement).toBe(second.querySelector('.go'));
    expect(panel.querySelector('[role="status"]')?.textContent).toContain('archivada');
  });

  it('si archivar falla lo dice y deja el aviso en la Bandeja', async () => {
    const { fixture, bell, api } = render();
    track(fixture);
    const panel = await open(fixture, bell);
    api.archiveNotification.mockImplementation(() => Promise.reject(new Error('offline')));

    tabPanel(panel).querySelector<HTMLButtonElement>('[aria-label="Archivar"]')!.click();
    await settle(fixture);

    expect(panel.querySelector('.failure')?.textContent).toContain('No pudimos archivarla');
    expect(tabPanel(panel).querySelectorAll('li').length).toBe(2);
  });

  it('muestra los estados de carga, vacío y error con reintento', async () => {
    let fail = true;
    const { fixture, bell, api } = render({
      list: () => (fail ? Promise.reject(new Error('offline')) : Promise.resolve(page([]))),
    });
    track(fixture);
    const panel = await open(fixture, bell);

    expect(panel.querySelector('[role="alert"]')?.textContent).toContain(
      'No pudimos cargar las notificaciones',
    );

    fail = false;
    button(panel, 'Reintentar')!.click();
    fixture.detectChanges();
    expect(panel.textContent).toContain('Cargando');

    await settle(fixture);
    expect(api.notifications).toHaveBeenCalledTimes(2);
    expect(panel.textContent).toContain('Bandeja al día');
  });

  it('con la barra reducida el panel se abre a la derecha de la campana', async () => {
    const { fixture, bell } = render({ rail: true });
    track(fixture);
    vi.spyOn(bell, 'getBoundingClientRect').mockReturnValue(
      DOMRect.fromRect({ x: 10, y: 600, width: 36, height: 36 }),
    );
    const panel = await open(fixture, bell);

    expect(panel.style.left).toBe('54px');
    expect(panel.classList).toContain('side');
  });
});
