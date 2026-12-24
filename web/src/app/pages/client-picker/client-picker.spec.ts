import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { TenantService } from '../../core/tenant/tenant.service';
import { stubLocalStorage } from '../../../testing/storage';
import { ClientPicker } from './client-picker';

describe('ClientPicker', () => {
  beforeEach(() => stubLocalStorage());
  afterEach(() => vi.unstubAllGlobals());

  it('usa el color de la aplicación y el logo del cliente, como el selector de contexto', async () => {
    URL.createObjectURL = () => 'blob:aenza';
    TestBed.configureTestingModule({
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    });
    TestBed.inject(TenantService).setProjects([
      {
        code: 'ihub-ai',
        name: 'iHub AI',
        color: 'plum',
        tenants: [{ code: 'aenza', name: 'Aenza', logoVersion: 'v1' }],
      },
    ]);
    const fixture = TestBed.createComponent(ClientPicker);
    fixture.detectChanges();
    const root = fixture.nativeElement as HTMLElement;

    const app = root.querySelector<HTMLElement>('.picker-avatar')!;
    expect(app.style.getPropertyValue('--cover')).toBe('var(--cover-plum)');

    root.querySelector<HTMLButtonElement>('.picker-card')!.click();
    fixture.detectChanges();
    TestBed.inject(HttpTestingController)
      .expectOne('/api/v1/me/tenants/aenza/logo')
      .flush(new Blob(['png']));
    await new Promise((resolve) => setTimeout(resolve));
    fixture.detectChanges();

    const client = root.querySelector<HTMLElement>('.picker-avatar.seal')!;
    expect(client.style.getPropertyValue('--cover')).toBe('var(--cover-plum)');
    expect(client.querySelector('ui-seal img')?.getAttribute('src')).toBe('blob:aenza');
  });
});
