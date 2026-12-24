import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { TenantLogos } from './tenant-logos';

describe('TenantLogos', () => {
  let controller: HttpTestingController;
  let logos: TenantLogos;
  const created: Blob[] = [];
  const revoked: string[] = [];

  beforeEach(() => {
    created.length = 0;
    revoked.length = 0;
    // jsdom no implementa las URL `blob:`.
    URL.createObjectURL = (blob: Blob) => {
      created.push(blob);
      return `blob:logo-${created.length}`;
    };
    URL.revokeObjectURL = (url: string) => void revoked.push(url);
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    controller = TestBed.inject(HttpTestingController);
    logos = TestBed.inject(TenantLogos);
  });

  const settle = () => new Promise((resolve) => setTimeout(resolve));

  it('pide cada versión una vez y libera la anterior al cambiar', async () => {
    expect(logos.src('aenza', 'v1')).toBeNull();
    expect(logos.src('aenza', 'v1')).toBeNull();
    controller.expectOne('/api/v1/me/tenants/aenza/logo').flush(new Blob(['png']));
    await settle();
    expect(logos.src('aenza', 'v1')).toBe('blob:logo-1');

    logos.src('aenza', 'v2');
    controller.expectOne('/api/v1/me/tenants/aenza/logo').flush(new Blob(['png2']));
    await settle();
    expect(logos.src('aenza', 'v2')).toBe('blob:logo-2');
    expect(revoked).toEqual(['blob:logo-1']);
    controller.verify();
  });

  it('sin versión no pide nada y si la descarga falla queda el sello', async () => {
    expect(logos.src('aenza', null)).toBeNull();
    controller.verify();

    logos.src('copeinca', 'v1');
    controller
      .expectOne('/api/v1/me/tenants/copeinca/logo')
      .flush(new Blob(), { status: 404, statusText: 'Not Found' });
    await settle();
    expect(logos.src('copeinca', 'v1')).toBeNull();
    controller.verify();
  });
});
