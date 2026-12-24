import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { stubLocalStorage } from '../../../testing/storage';
import { TenantService } from './tenant.service';
import { TenantSwitch } from './tenant-switch';

@Component({ template: '' })
class Page {}

const routes = [
  { path: 'busquedas', component: Page },
  { path: 'busquedas/:id', component: Page, data: { onTenantSwitch: '/busquedas' } },
  { path: 'monitoreo', component: Page },
  { path: 'tableros/:vista', component: Page },
];

describe('TenantSwitch', () => {
  let tenant: TenantService;
  let router: Router;
  let rule: TenantSwitch;

  beforeEach(async () => {
    stubLocalStorage();
    TestBed.configureTestingModule({ providers: [provideRouter(routes)] });
    tenant = TestBed.inject(TenantService);
    tenant.setProjects([
      {
        code: 'radar-dev-local',
        name: 'Radar',
        tenants: [
          { code: 'demo-a', name: 'A' },
          { code: 'demo-b', name: 'B' },
        ],
      },
    ]);
    router = TestBed.inject(Router);
    rule = TestBed.inject(TenantSwitch);
    TestBed.tick();
  });

  afterEach(() => vi.unstubAllGlobals());

  const switchTo = async (url: string, code: string, adopt = false) => {
    await router.navigateByUrl(url);
    if (adopt) {
      tenant.adopt(code);
    } else {
      tenant.select(code);
    }
    TestBed.tick();
    await vi.waitFor(() => expect(rule.leaving()).toBe(false));
    return router.url;
  };

  it('sale del detalle de un recurso del cliente anterior hacia su lista', async () => {
    expect(await switchTo('/busquedas/abc', 'demo-b')).toBe('/busquedas');
  });

  it('deja las páginas que no dependen de un id donde están', async () => {
    expect(await switchTo('/monitoreo', 'demo-b')).toBe('/monitoreo');
    expect(await switchTo('/tableros/terceros', 'demo-a')).toBe('/tableros/terceros');
  });

  it('no sale del detalle si el cliente no cambia', async () => {
    expect(await switchTo('/busquedas/abc', 'demo-a')).toBe('/busquedas/abc');
  });

  it('respeta el cliente que trae un enlace', async () => {
    expect(await switchTo('/busquedas/abc', 'demo-b', true)).toBe('/busquedas/abc');
  });
});
