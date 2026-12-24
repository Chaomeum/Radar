import { AfterViewInit, Component, ElementRef, inject, viewChild } from '@angular/core';
import { AuthService } from '../../core/auth/auth.service';
import { DEV_PERSONAS } from '../../../environments/dev-auth';

@Component({
  selector: 'login-screen',
  template: `
    <main class="wrap">
      <section class="card login">
        <span class="logo" aria-hidden="true"></span>
        @if (auth.signInError(); as failure) {
          <h1 #heading tabindex="-1">No se pudo iniciar sesión</h1>
          <div class="alert error" role="alert" aria-live="assertive">
            <p>{{ failure.message }}</p>
            @if (failure.code) {
              <p>
                Código: <code>{{ failure.code }}</code>
              </p>
            }
            @if (failure.traceId) {
              <p>
                Identificador de seguimiento: <code>{{ failure.traceId }}</code>
              </p>
            }
          </div>
          <button type="button" class="btn primary" (click)="auth.signIn()">Reintentar</button>
        } @else if (auth.devSignedOut()) {
          <h1 #heading tabindex="-1">Sesión cerrada</h1>
          <p>Elige con qué identidad de desarrollo quieres volver a entrar.</p>
          @for (p of personas; track p.email) {
            <button type="button" class="btn primary" (click)="auth.switchPersona(p.email)">
              Entrar como {{ p.label }}
            </button>
          }
        } @else {
          <h1 #heading tabindex="-1">Radar</h1>
          <p>
            Consulta fuentes públicas sobre personas y empresas para los clientes de EY Integrity.
          </p>
          <button type="button" class="btn primary" (click)="auth.signIn()">
            Iniciar sesión con EY SSO
          </button>
        }
      </section>
    </main>
  `,
  styles: `
    .wrap {
      display: grid;
      place-items: center;
      min-height: 100vh;
      padding: var(--space-4);
    }
    .login {
      display: grid;
      gap: var(--space-4);
      width: 100%;
      max-width: 420px;
      padding: var(--space-5);
      justify-items: start;
    }
    .logo {
      width: 24px;
      height: 24px;
      border-radius: 50%;
      border: 4px solid var(--brand);
    }
    h1,
    p {
      margin: 0;
    }
    h1:focus {
      outline: none;
    }
    .alert {
      width: 100%;
      margin: 0;
      overflow-wrap: anywhere;
    }
    .alert p + p {
      margin-top: var(--space-2);
    }
  `,
})
export class LoginScreen implements AfterViewInit {
  protected readonly auth = inject(AuthService);
  protected readonly personas = DEV_PERSONAS;
  private readonly heading = viewChild<ElementRef<HTMLElement>>('heading');

  ngAfterViewInit(): void {
    this.heading()?.nativeElement.focus();
  }
}
