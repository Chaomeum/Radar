import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { AuthService } from '../../core/auth/auth.service';
import { PortalFlags } from '../../core/config/portal-flags';
import { HelpService } from '../../core/help/help.service';
import { PreferencesService } from '../../core/preferences/preferences.service';
import { stubLocalStorage } from '../../../testing/storage';
import { UserMenu } from './user-menu';

async function open(photo: string | null = null, links: { help?: string; feedback?: string } = {}) {
  TestBed.configureTestingModule({
    providers: [
      provideRouter([]),
      {
        provide: AuthService,
        useValue: {
          me: signal({ role: 'Operator', displayName: 'Ana Ruiz', email: 'a@ey.com', roles: [] }),
          photo: signal(photo),
          logout: vi.fn(),
        },
      },
    ],
  });
  const flags = TestBed.inject(PortalFlags);
  flags.helpUrl.set(links.help ?? null);
  flags.feedbackUrl.set(links.feedback ?? null);
  const fixture = TestBed.createComponent(UserMenu);
  document.body.appendChild(fixture.nativeElement);
  fixture.detectChanges();
  const trigger = (fixture.nativeElement as HTMLElement).querySelector<HTMLButtonElement>(
    '.me-btn',
  )!;
  trigger.click();
  fixture.detectChanges();
  await fixture.whenStable();
  fixture.detectChanges();
  const panel = document.querySelector<HTMLElement>('[role="dialog"][aria-label="Cuenta"]')!;
  return { fixture, trigger, panel };
}

describe('UserMenu', () => {
  beforeEach(() => stubLocalStorage());

  afterEach(() => {
    vi.unstubAllGlobals();
    delete document.documentElement.dataset['theme'];
  });

  it('muestra iniciales y rol, y el tema se elige con las flechas', async () => {
    const { fixture, trigger, panel } = await open();
    const group = panel.querySelector<HTMLElement>('[role="radiogroup"]')!;

    expect(trigger.textContent).toContain('AR');
    expect(trigger.textContent).toContain('Operador');
    expect(group.querySelector('[aria-checked="true"]')?.getAttribute('aria-label')).toBe(
      'Sistema',
    );

    group.dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowRight', bubbles: true }));
    fixture.detectChanges();

    expect(TestBed.inject(PreferencesService).theme()).toBe('light');
    expect(group.querySelector('[aria-checked="true"]')?.getAttribute('aria-label')).toBe('Claro');
    fixture.destroy();
    fixture.nativeElement.remove();
  });

  it('Escape cierra el panel y devuelve el foco al botón', async () => {
    const { fixture, trigger, panel } = await open();
    const focus = vi.spyOn(trigger, 'focus');

    panel.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
    fixture.detectChanges();

    expect(trigger.getAttribute('aria-expanded')).toBe('false');
    expect(focus).toHaveBeenCalled();
    fixture.destroy();
    fixture.nativeElement.remove();
  });

  it('sin foto ni enlaces configurados muestra iniciales, Ayuda y oculta Comentarios', async () => {
    const { fixture, trigger, panel } = await open();

    expect(trigger.querySelector('.avatar img')).toBeNull();
    expect(panel.textContent).toContain('Ayuda');
    expect(panel.textContent).not.toContain('Enviar comentarios');
    fixture.destroy();
    fixture.nativeElement.remove();
  });

  it('«Ayuda» abre el panel de ayuda, cierra el menú y deja el foco en el botón', async () => {
    const { fixture, trigger, panel } = await open();
    const focus = vi.spyOn(trigger, 'focus');
    const help = TestBed.inject(HelpService);

    [...panel.querySelectorAll('button')].find((b) => b.textContent?.trim() === 'Ayuda')!.click();
    fixture.detectChanges();

    expect(help.opened()).toBe(true);
    expect(trigger.getAttribute('aria-expanded')).toBe('false');
    expect(focus).toHaveBeenCalled();
    fixture.destroy();
    fixture.nativeElement.remove();
  });

  it('con foto de Entra y comentarios configurados los muestra', async () => {
    const { fixture, trigger, panel } = await open('blob:foto', {
      help: 'https://ayuda.example/radar',
      feedback: 'mailto:radar@example.com',
    });
    const links = [...panel.querySelectorAll<HTMLAnchorElement>('a[target="_blank"]')];

    expect(trigger.querySelector('.avatar img')?.getAttribute('src')).toBe('blob:foto');
    expect(trigger.textContent).not.toContain('AR');
    expect(panel.querySelector('.avatar img')?.getAttribute('src')).toBe('blob:foto');
    // The external guide lives in the help panel, not in the menu.
    expect(links.map((a) => a.getAttribute('href'))).toEqual(['mailto:radar@example.com']);
    expect(links.every((a) => a.rel.includes('noopener'))).toBe(true);
    fixture.destroy();
    fixture.nativeElement.remove();
  });
});
