import { TestBed } from '@angular/core/testing';
import { signal } from '@angular/core';
import { AuthService } from '../../core/auth/auth.service';
import { LoginScreen } from './login-screen';

function render(state: { signInError?: unknown; devSignedOut?: boolean }) {
  const signIn = vi.fn();
  const switchPersona = vi.fn();
  TestBed.configureTestingModule({
    providers: [
      {
        provide: AuthService,
        useValue: {
          signInError: signal(state.signInError ?? null),
          devSignedOut: signal(state.devSignedOut ?? false),
          signIn,
          switchPersona,
        },
      },
    ],
  });
  const fixture = TestBed.createComponent(LoginScreen);
  document.body.appendChild(fixture.nativeElement);
  fixture.detectChanges();
  return { fixture, el: fixture.nativeElement as HTMLElement, signIn, switchPersona };
}

describe('LoginScreen', () => {
  it('muestra el botón de login, enfoca el título y llama a signIn', () => {
    const { fixture, el, signIn } = render({});
    const heading = el.querySelector('h1')!;
    expect(document.activeElement).toBe(heading);
    const button = el.querySelector('button')!;
    expect(button.textContent).toContain('Iniciar sesión con EY SSO');
    button.click();
    expect(signIn).toHaveBeenCalled();
    fixture.nativeElement.remove();
  });

  it('tras cerrar sesión en desarrollo ofrece ambas identidades y entra con la elegida', () => {
    const { fixture, el, switchPersona } = render({ devSignedOut: true });
    const buttons = [...el.querySelectorAll('button')];
    expect(el.querySelector('h1')!.textContent).toContain('Sesión cerrada');
    expect(buttons.map((b) => b.textContent!.trim())).toEqual([
      'Entrar como Administrador EY',
      'Entrar como Cliente demo A',
    ]);
    buttons[0].click();
    expect(switchPersona).toHaveBeenCalledWith('dev.admin@radar.local');
    fixture.nativeElement.remove();
  });

  it('muestra el error con código, trace id y Reintentar en una región viva', () => {
    const { fixture, el, signIn } = render({
      signInError: { message: 'Falló.', code: 'AADSTS65005', traceId: 'abc-123' },
    });
    const alert = el.querySelector('[role="alert"]')!;
    expect(alert.getAttribute('aria-live')).toBe('assertive');
    expect(alert.textContent).toContain('AADSTS65005');
    expect(alert.textContent).toContain('abc-123');
    const retry = el.querySelector('button')!;
    expect(retry.textContent).toContain('Reintentar');
    retry.click();
    expect(signIn).toHaveBeenCalled();
    fixture.nativeElement.remove();
  });
});
