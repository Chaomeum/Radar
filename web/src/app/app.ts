import { Component, inject } from '@angular/core';
import { AuthService } from './core/auth/auth.service';
import { AppShell } from './widgets/app-shell/app-shell';
import { LoginScreen } from './widgets/login-screen/login-screen';

@Component({
  selector: 'app-root',
  imports: [AppShell, LoginScreen],
  template: `
    @if (auth.needsLogin() || auth.signInError() || auth.devSignedOut()) {
      <login-screen />
    } @else {
      <app-shell />
    }
  `,
})
export class App {
  protected readonly auth = inject(AuthService);
}
