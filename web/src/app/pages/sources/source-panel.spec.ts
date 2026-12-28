import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ConfirmService } from '../../core/ui/confirm.service';
import type { SourceInfo } from '../../entities/radar.models';
import { SourcePanel } from './source-panel';

const SOURCE: SourceInfo = {
  code: 'pe-sunat',
  name: 'SUNAT',
  description: 'Registro tributario',
  country: 'PE',
  category: 'Tax',
  subjectTypes: ['Company'],
  requirements: [{ field: 'taxId', description: 'RUC' }],
  executionProfile: 'Browser',
  cacheTtlHours: 24,
  timeoutSeconds: 30,
  updatedAt: '2026-01-01T00:00:00Z',
  selected: true,
  isActive: true,
  websiteUrl: 'https://sunat.example',
};
const PATCH = '/api/v1/admin/sources/pe-sunat';
const tick = () => new Promise((resolve) => setTimeout(resolve));

function render(canManage: boolean) {
  TestBed.configureTestingModule({
    providers: [
      provideHttpClient(),
      provideHttpClientTesting(),
      { provide: ConfirmService, useValue: { ask: async () => true } },
    ],
  });
  const controller = TestBed.inject(HttpTestingController);
  const fixture = TestBed.createComponent(SourcePanel);
  fixture.componentRef.setInput('source', SOURCE);
  fixture.componentRef.setInput('canManage', canManage);
  const changed: SourceInfo[] = [];
  const removed: string[] = [];
  fixture.componentInstance.changed.subscribe((s) => changed.push(s));
  fixture.componentInstance.removed.subscribe((code) => removed.push(code));
  fixture.detectChanges();
  const root = fixture.nativeElement as HTMLElement;
  const button = (text: string) =>
    [...root.querySelectorAll('button')].find((b) => b.textContent?.trim() === text) ?? null;
  return { fixture, controller, root, button, changed, removed };
}

describe('SourcePanel', () => {
  it('el operador ve la configuración y las direcciones sin poder cambiarlas', () => {
    const { root, button } = render(false);
    expect(root.querySelector('h2')?.textContent).toContain('SUNAT');
    expect(root.textContent).toContain('24 h');
    expect(root.textContent).toContain('RUC válido de 11 dígitos');
    expect(root.textContent).toContain('Personas jurídicas');
    expect(root.querySelector('a[href="https://sunat.example"]')).not.toBeNull();
    expect(root.querySelector('app-source-endpoints')).not.toBeNull();
    expect(root.querySelector('textarea, input[type=number]')).toBeNull();
    expect(button('Guardar cambios')).toBeNull();
    expect(button('Deshabilitar')).toBeNull();
    expect(button('Eliminar')).toBeNull();
  });

  it('el administrador guarda la configuración editada y avisa a la página', async () => {
    const { fixture, controller, root, button, changed } = render(true);
    expect(button('Guardar cambios')?.disabled).toBe(true);
    const cache = root.querySelector('input[name=cache]') as HTMLInputElement;
    cache.value = '48';
    cache.dispatchEvent(new Event('input'));
    fixture.detectChanges();
    expect(button('Guardar cambios')?.disabled).toBe(false);
    (root.querySelector('form') as HTMLFormElement).dispatchEvent(new Event('submit'));
    const request = controller.expectOne(PATCH);
    expect(request.request.method).toBe('PATCH');
    expect(request.request.body).toEqual({
      description: 'Registro tributario',
      cacheTtlHours: 48,
      timeoutSeconds: 30,
    });
    request.flush({ ...SOURCE, cacheTtlHours: 48 });
    await tick();
    expect(changed).toEqual([expect.objectContaining({ code: 'pe-sunat', cacheTtlHours: 48 })]);
  });

  it('el administrador deshabilita la fuente tras confirmar', async () => {
    const { controller, button, changed } = render(true);
    button('Deshabilitar')?.click();
    await tick();
    const request = controller.expectOne(PATCH);
    expect(request.request.body).toEqual({ isActive: false });
    request.flush({ ...SOURCE, isActive: false });
    await tick();
    expect(changed).toEqual([expect.objectContaining({ code: 'pe-sunat', isActive: false })]);
  });

  it('el administrador elimina la fuente tras confirmar', async () => {
    const { controller, button, removed } = render(true);
    button('Eliminar')?.click();
    await tick();
    const request = controller.expectOne(PATCH);
    expect(request.request.method).toBe('DELETE');
    request.flush(null);
    await tick();
    expect(removed).toEqual(['pe-sunat']);
  });
});
