import { inject } from '@angular/core';
import { type CanActivateFn, type CanMatchFn, Router } from '@angular/router';
import { AuthService } from './auth.service';

/**
 * Las secciones de administración son solo para administradores (la API exige Tenants.Manage):
 * los usuarios de un cliente vuelven a su inicio y los operadores ven la página de acceso prohibido.
 */
export const adminOnly: CanActivateFn = () => {
  const auth = inject(AuthService);
  const router = inject(Router);
  if (auth.isClient()) {
    return router.createUrlTree(['/inicio']);
  }
  return auth.isOperator() ? router.createUrlTree(['/prohibido']) : true;
};

/** Coincide solo para usuarios de un cliente (por ejemplo, la vista de solo lectura de fuentes). */
export const clientOnly: CanMatchFn = () => inject(AuthService).isClient();
