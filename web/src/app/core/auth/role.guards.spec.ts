import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import {
  Router,
  UrlTree,
  type ActivatedRouteSnapshot,
  type RouterStateSnapshot,
} from '@angular/router';
import { AuthService } from './auth.service';
import { adminOnly } from './role.guards';

type Role = 'Admin' | 'Operator' | 'Client' | null;

function runAdminOnly(role: Role): boolean | UrlTree {
  const me = signal(role ? { role } : null);
  TestBed.configureTestingModule({
    providers: [
      {
        provide: AuthService,
        useValue: {
          isAdmin: () => me()?.role === 'Admin',
          isClient: () => me()?.role === 'Client',
          isOperator: () => me()?.role === 'Operator',
        },
      },
    ],
  });
  return TestBed.runInInjectionContext(() =>
    adminOnly({} as ActivatedRouteSnapshot, {} as RouterStateSnapshot),
  ) as boolean | UrlTree;
}

describe('adminOnly', () => {
  it('deja pasar al administrador', () => {
    expect(runAdminOnly('Admin')).toBe(true);
  });

  it('deja pasar cuando aún no hay usuario (desarrollo sin /me)', () => {
    expect(runAdminOnly(null)).toBe(true);
  });

  it('manda al usuario de un cliente a su inicio', () => {
    const result = runAdminOnly('Client');
    expect(TestBed.inject(Router).serializeUrl(result as UrlTree)).toBe('/inicio');
  });

  it('manda al operador a la página de acceso prohibido', () => {
    const result = runAdminOnly('Operator');
    expect(TestBed.inject(Router).serializeUrl(result as UrlTree)).toBe('/prohibido');
  });
});
