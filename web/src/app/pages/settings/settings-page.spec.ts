import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { AuthService } from '../../core/auth/auth.service';
import { PreferencesService } from '../../core/preferences/preferences.service';
import { stubLocalStorage } from '../../../testing/storage';
import { SettingsPage } from './settings-page';

function render(role: 'Admin' | 'Client') {
  TestBed.configureTestingModule({
    providers: [
      {
        provide: AuthService,
        useValue: {
          me: signal({ role, displayName: 'Ana', email: 'a@ey.com', roles: [], tenants: ['x'] }),
          isClient: () => role === 'Client',
        },
      },
    ],
  });
  const fixture = TestBed.createComponent(SettingsPage);
  fixture.detectChanges();
  return { fixture, el: fixture.nativeElement as HTMLElement };
}

describe('SettingsPage', () => {
  beforeEach(() => stubLocalStorage());

  afterEach(() => {
    vi.unstubAllGlobals();
    delete document.documentElement.dataset['theme'];
  });

  it('elegir un tema lo aplica al instante', () => {
    const { fixture, el } = render('Admin');
    const dark = el.querySelector<HTMLInputElement>('input[name="theme"][value="dark"]')!;

    dark.click();
    fixture.detectChanges();

    expect(TestBed.inject(PreferencesService).theme()).toBe('dark');
    expect(dark.checked).toBe(true);
  });

  it('el administrador decide qué ve al entrar', () => {
    const { fixture, el } = render('Admin');
    const [ask, last] = el.querySelectorAll<HTMLInputElement>('input[name="start"]');

    expect(ask.checked).toBe(true);
    last.click();
    fixture.detectChanges();

    expect(TestBed.inject(PreferencesService).rememberContext()).toBe(true);
  });

  it('el cliente ve sus clientes asignados y no la opción de qué ver al entrar', () => {
    const { el } = render('Client');

    expect(el.textContent?.replace(/\s+/g, ' ')).toContain('Cliente · 1 cliente asignado');
    expect(el.querySelector('input[name="start"]')).toBeNull();
  });
});
