import {
  ApplicationConfig,
  provideAppInitializer,
  provideBrowserGlobalErrorListeners,
  inject,
} from '@angular/core';
import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { provideRouter, withComponentInputBinding } from '@angular/router';
import { routes } from './app.routes';
import { AuthService } from './core/auth/auth.service';
import { PortalFlags } from './core/config/portal-flags';
import { PreferencesService } from './core/preferences/preferences.service';
import { identityInterceptor } from './core/http/identity.interceptor';

export const appConfig: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    provideAppInitializer(() => inject(AuthService).init()),
    provideAppInitializer(() => inject(PortalFlags).load()),
    // Sigue al tema del sistema desde el arranque, también en la pantalla de inicio de sesión.
    provideAppInitializer(() => void inject(PreferencesService)),
    provideRouter(routes, withComponentInputBinding()),
    provideHttpClient(withInterceptors([identityInterceptor])),
  ],
};
