import { HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { from, switchMap } from 'rxjs';
import { environment } from '../../../environments/environment';
import { AuthService } from '../auth/auth.service';
import { TenantService } from '../tenant/tenant.service';

// En desarrollo la identidad se simula con headers; en QA y producción se agrega el token de Entra del usuario y,
// igual que en desarrollo, el proyecto y el cliente elegidos en el portal.
export const identityInterceptor: HttpInterceptorFn = (req, next) => {
  if (!req.url.startsWith(environment.apiBaseUrl)) {
    return next(req);
  }
  const context = inject(TenantService);
  const auth = inject(AuthService);
  const devAuth = environment.devAuth;
  const withContext = (headers: Record<string, string>) => {
    const project = context.project() ?? devAuth?.application;
    if (project) {
      headers['X-Radar-Application'] = project;
    }
    // A request may target another client explicitly (the EY admin cross-client inbox marks items read per client).
    const tenant = context.current();
    if (tenant && !req.headers.has('X-Radar-Tenant')) {
      headers['X-Radar-Tenant'] = tenant;
    }
    return headers;
  };

  if (devAuth) {
    return next(req.clone({ setHeaders: withContext({ 'X-Radar-User': auth.persona() }) }));
  }
  if (!auth.enabled()) {
    return next(req);
  }
  return from(auth.token()).pipe(
    switchMap((token) =>
      next(req.clone({ setHeaders: withContext({ Authorization: `Bearer ${token}` }) })),
    ),
  );
};
