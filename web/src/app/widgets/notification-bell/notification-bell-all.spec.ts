import { Component } from '@angular/core';
import { type ComponentFixture, TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { RadarApi } from '../../core/api/radar-api';
import { AuthService } from '../../core/auth/auth.service';
import { UnreadNotifications } from '../../core/notifications/unread-notifications';
import { TenantService } from '../../core/tenant/tenant.service';
import { expectNoA11yViolations } from '../../../testing/a11y';
import { stubLocalStorage } from '../../../testing/storage';
import { NotificationBell } from './notification-bell';

@Component({ template: '' })
class Blank {}

@Component({
  imports: [NotificationBell],
  template: `<button type="button" appNotificationBell>Campana</button>`,
})
class Host {}

const notice = (id: string, tenant: 'demo-a' | 'demo-b' | 'ajeno', readAt: string | null) => ({
  id,
  tenantId: `id-${tenant}`,
  tenantCode: tenant,
  tenantName: `Cliente ${tenant}`,
  type: 'monitoring.run.completed',
  data: { runId: `run-${id}`, suppliersChanged: 2 },
  link: null,
  createdAt: '2026-01-26T03:10:00Z',
  readAt,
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

function render(role: string) {
  const api = {
    notifications: vi.fn(() => Promise.resolve(page([]))),
    unreadNotifications: vi.fn(() => Promise.resolve(0)),
    markNotificationRead: vi.fn(() => Promise.resolve({ updated: 1 })),
    markAllNotificationsRead: vi.fn(() => Promise.resolve({ updated: 0 })),
    emailDeliveries: vi.fn(() => Promise.resolve(page([]))),
    adminNotifications: vi.fn(() =>
      Promise.resolve(
        page([
          notice('b1', 'demo-b', null),
          notice('x1', 'ajeno', null),
          notice('a1', 'demo-a', '2026-01-27'),
        ]),
      ),
    ),
    adminUnreadCounts: vi.fn(() =>
      Promise.resolve([
        { tenantId: 'id-ajeno', tenantCode: 'ajeno', tenantName: 'Cliente ajeno', count: 1 },
        { tenantId: 'id-demo-b', tenantCode: 'demo-b', tenantName: 'Cliente demo-b', count: 1 },
      ]),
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
  TestBed.inject(AuthService).me.set({ role, email: 'yo@ey.com' } as never);
  const tenant = TestBed.inject(TenantService);
  tenant.projects.set([
    {
      code: 'app',
      name: 'App',
      tenants: [
        { code: 'demo-a', name: 'Cliente demo-a' },
        { code: 'demo-b', name: 'Cliente demo-b' },
      ],
    },
  ]);
  tenant.project.set('app');
  tenant.current.set('demo-a');
  TestBed.inject(UnreadNotifications).count.set(0);
  const fixture = TestBed.createComponent(Host);
  document.body.appendChild(fixture.nativeElement);
  fixture.detectChanges();
  const bell = (fixture.nativeElement as HTMLElement).querySelector<HTMLButtonElement>('button')!;
  return { fixture, bell, api, tenant };
}

async function settle(fixture: ComponentFixture<unknown>): Promise<void> {
  fixture.detectChanges();
  await fixture.whenStable();
  await new Promise((resolve) => setTimeout(resolve));
  fixture.detectChanges();
}

const button = (root: ParentNode, text: string) =>
  [...root.querySelectorAll<HTMLButtonElement>('button')].find((b) =>
    b.textContent?.includes(text),
  );

async function openAll(fixture: ComponentFixture<unknown>, bell: HTMLButtonElement) {
  bell.click();
  await settle(fixture);
  const panel = document.querySelector<HTMLElement>('[role="dialog"]')!;
  button(panel, 'Todos los clientes')!.click();
  await settle(fixture);
  return panel;
}

describe('NotificationBell, bandeja de todos los clientes', () => {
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

  it.each(['Operator', 'Client'])('%s no ve el selector de clientes', async (role) => {
    const { fixture, bell, api } = render(role);
    track(fixture);
    bell.click();
    await settle(fixture);
    const panel = document.querySelector<HTMLElement>('[role="dialog"]')!;

    expect(panel.querySelector('.scope')).toBeNull();
    expect(button(panel, 'Todos los clientes')).toBeUndefined();
    expect(api.adminNotifications).not.toHaveBeenCalled();
  });

  it('el administrador ve las notificaciones de todos los clientes con el nombre de cada uno', async () => {
    const { fixture, bell, api } = render('Admin');
    track(fixture);
    const panel = await openAll(fixture, bell);
    const items = [...panel.querySelectorAll<HTMLElement>('[role="tabpanel"] li')];

    expect(api.adminNotifications).toHaveBeenCalledWith(0, 8, { tenantId: null });
    expect(button(panel, 'Todos los clientes')!.getAttribute('aria-pressed')).toBe('true');
    expect(panel.querySelector('.client')?.textContent).toContain('Todos los clientes');
    expect(items.length).toBe(3);
    expect(items[0].textContent).toContain('Cliente demo-b');
    expect(items[0].classList).toContain('unread');
    expect(items[2].classList).not.toContain('unread');
    // Marking every client at once is not offered: read state belongs to each client's team.
    expect(button(panel, 'Marcar todo como leído')).toBeUndefined();
    await expectNoA11yViolations(fixture);

    button(panel, 'Este cliente')!.click();
    await settle(fixture);
    expect(panel.querySelector('.client')?.textContent).toContain('Cliente demo-a');
  });

  it('los clientes con no leídas filtran la bandeja', async () => {
    const { fixture, bell, api } = render('Admin');
    track(fixture);
    const panel = await openAll(fixture, bell);

    button(panel.querySelector('.clients')!, 'Cliente ajeno')!.click();
    await settle(fixture);

    expect(api.adminNotifications).toHaveBeenLastCalledWith(0, 8, { tenantId: 'id-ajeno' });
    expect(button(panel, 'Cliente ajeno')!.getAttribute('aria-pressed')).toBe('true');
  });

  it('marca como leída con el cliente de la notificación, sin cambiar de cliente', async () => {
    const { fixture, bell, api, tenant } = render('Admin');
    track(fixture);
    const panel = await openAll(fixture, bell);
    const first = panel.querySelector<HTMLElement>('[role="tabpanel"] li')!;

    first.querySelector<HTMLButtonElement>('.act')!.click();
    await settle(fixture);

    expect(api.markNotificationRead).toHaveBeenCalledWith('b1', 'demo-b');
    expect(tenant.current()).toBe('demo-a');
    expect(first.classList).not.toContain('unread');
    expect(button(panel.querySelector('.clients')!, 'Cliente demo-b')).toBeUndefined();
    expect(panel.querySelector('[role="status"]')?.textContent).toContain('Cliente demo-b');
  });

  it('abrir una notificación cambia a su cliente y abre su revisión', async () => {
    const { fixture, bell, api, tenant } = render('Admin');
    track(fixture);
    const panel = await openAll(fixture, bell);

    panel.querySelector<HTMLButtonElement>('[role="tabpanel"] li .go')!.click();
    await settle(fixture);

    expect(api.markNotificationRead).toHaveBeenCalledWith('b1', 'demo-b');
    expect(tenant.current()).toBe('demo-b');
    expect(TestBed.inject(Router).url).toBe('/monitoreo?corrida=run-b1');
  });

  it('una notificación de un cliente fuera de sus aplicaciones avisa en lugar de navegar', async () => {
    const { fixture, bell, tenant } = render('Admin');
    track(fixture);
    const panel = await openAll(fixture, bell);

    panel.querySelectorAll<HTMLButtonElement>('[role="tabpanel"] li .go')[1].click();
    await settle(fixture);

    expect(tenant.current()).toBe('demo-a');
    expect(TestBed.inject(Router).url).toBe('/');
    expect(panel.querySelector('[role="alert"]')?.textContent).toContain('Cliente ajeno');
  });
});
