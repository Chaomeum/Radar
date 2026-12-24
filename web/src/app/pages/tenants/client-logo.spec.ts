import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ConfirmService } from '../../core/ui/confirm.service';
import { ClientLogo, type LogoChange } from './client-logo';

describe('ClientLogo', () => {
  let controller: HttpTestingController;
  const ask = vi.fn();

  beforeEach(() => {
    ask.mockReset();
    URL.createObjectURL = () => 'blob:logo';
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        { provide: ConfirmService, useValue: { ask } },
      ],
    });
    controller = TestBed.inject(HttpTestingController);
  });

  const render = (logoVersion: string | null = null) => {
    const fixture = TestBed.createComponent(ClientLogo);
    fixture.componentRef.setInput('code', 'aenza');
    fixture.componentRef.setInput('name', 'Aenza');
    fixture.componentRef.setInput('tenants', [
      { id: 't', code: 'aenza', name: 'Aenza', isActive: true, applications: [], logoVersion },
    ]);
    const changes: LogoChange[] = [];
    fixture.componentInstance.changed.subscribe((c) => changes.push(c));
    fixture.detectChanges();
    return { fixture, root: fixture.nativeElement as HTMLElement, changes };
  };

  const choose = (root: HTMLElement, file: File) => {
    const input = root.querySelector<HTMLInputElement>('input[type=file]')!;
    Object.defineProperty(input, 'files', { value: [file], configurable: true });
    input.dispatchEvent(new Event('change'));
  };

  const settle = async (fixture: { detectChanges(): void }) => {
    await new Promise((resolve) => setTimeout(resolve));
    fixture.detectChanges();
  };

  it('rechaza sin subir un archivo que no es imagen o que pesa más de 256 KB', () => {
    const { fixture, root } = render();
    choose(root, new File(['x'], 'logo.svg', { type: 'image/svg+xml' }));
    fixture.detectChanges();
    expect(root.querySelector('[role=alert]')?.textContent).toBeTruthy();

    choose(root, new File([new Uint8Array(256 * 1024 + 1)], 'logo.png', { type: 'image/png' }));
    fixture.detectChanges();
    expect(root.querySelector('[role=alert]')?.textContent).toBeTruthy();
    controller.verify();
  });

  it('sube el logo y avisa la nueva versión', async () => {
    const { fixture, root, changes } = render();
    expect(root.textContent).toContain('Subir logo');
    choose(root, new File(['png'], 'logo.png', { type: 'image/png' }));

    const put = controller.expectOne('/api/v1/admin/tenants/aenza/logo');
    expect(put.request.method).toBe('PUT');
    expect((put.request.body as FormData).get('file')).toBeInstanceOf(File);
    put.flush({
      id: 't',
      code: 'aenza',
      name: 'Aenza',
      isActive: true,
      applications: [],
      logoVersion: 'v2',
    });
    await settle(fixture);

    expect(changes).toEqual([{ code: 'aenza', logoVersion: 'v2' }]);
  });

  it('quita el logo solo después de confirmar', async () => {
    const { fixture, root, changes } = render('v1');
    controller.expectOne('/api/v1/me/tenants/aenza/logo').flush(new Blob(['png']));
    await settle(fixture);
    expect(root.querySelector('ui-seal img')?.getAttribute('src')).toBe('blob:logo');
    const remove = Array.from(root.querySelectorAll('button')).find((b) =>
      b.textContent?.includes('Quitar'),
    )!;

    ask.mockResolvedValueOnce(false);
    remove.click();
    await settle(fixture);
    controller.verify();

    ask.mockResolvedValueOnce(true);
    remove.click();
    await settle(fixture);
    const del = controller.expectOne('/api/v1/admin/tenants/aenza/logo');
    expect(del.request.method).toBe('DELETE');
    del.flush(null);
    await settle(fixture);
    expect(changes).toEqual([{ code: 'aenza', logoVersion: null }]);
  });
});
