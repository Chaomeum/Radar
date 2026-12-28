import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { AuthService } from '../../core/auth/auth.service';
import { ConfirmService } from '../../core/ui/confirm.service';
import { SourcesPage } from './sources-page';

const SOURCE = {
  code: 'pe-sunat',
  name: 'SUNAT',
  description: 'Registro tributario',
  country: 'PE',
  category: 'Tax',
  subjectTypes: ['Company'],
  requirements: [],
  executionProfile: 'Browser',
  cacheTtlHours: 24,
  timeoutSeconds: 30,
  updatedAt: '2026-01-01T00:00:00Z',
  selected: true,
  isActive: true,
};

async function render(operator: boolean) {
  TestBed.configureTestingModule({
    providers: [
      provideHttpClient(),
      provideHttpClientTesting(),
      { provide: AuthService, useValue: { isOperator: () => operator } },
      { provide: ConfirmService, useValue: { ask: async () => true } },
    ],
  });
  const controller = TestBed.inject(HttpTestingController);
  const fixture = TestBed.createComponent(SourcesPage);
  fixture.detectChanges();
  controller.expectOne('/api/v1/sources').flush([SOURCE]);
  await new Promise((resolve) => setTimeout(resolve));
  const admin = controller.match('/api/v1/admin/sources');
  admin.forEach((request) => request.flush([]));
  await new Promise((resolve) => setTimeout(resolve));
  fixture.detectChanges();
  return { fixture, controller, root: fixture.nativeElement as HTMLElement, admin };
}

const headers = (root: HTMLElement) =>
  [...root.querySelectorAll('thead th')].map((th) =>
    (th.textContent ?? '').replace(/[↑↓]/g, '').trim(),
  );
const open = (root: HTMLElement) =>
  (root.querySelector('tbody button.cell-link') as HTMLButtonElement).click();

describe('SourcesPage', () => {
  it('la tabla muestra solo las columnas para elegir y las acciones viven en el panel', async () => {
    const { root } = await render(false);
    expect(headers(root).slice(1)).toEqual([
      'Fuente',
      'Ámbito y datos de consulta',
      'Categoría',
      'Caché',
      'Actualizada',
    ]);
    expect(root.querySelector('ui-row-actions')).toBeNull();
    expect(root.querySelector('tbody')?.textContent).toContain('Perú');
  });

  it('muestra a quién aplica cada fuente y filtra por persona natural o jurídica', async () => {
    const { fixture, root } = await render(false);
    expect(root.querySelector('tbody .applies')?.textContent).toContain('Persona jurídica');
    const page = fixture.componentInstance as unknown as { setSubject(v: string): void };
    page.setSubject('Person');
    fixture.detectChanges();
    expect(root.querySelector('tbody button.cell-link')).toBeNull();
    page.setSubject('Company');
    fixture.detectChanges();
    expect(root.querySelector('tbody button.cell-link')).not.toBeNull();
  });

  it('administrador y operador abren el panel de la fuente desde su nombre', async () => {
    for (const operator of [false, true]) {
      TestBed.resetTestingModule();
      const { fixture, root } = await render(operator);
      expect(root.querySelector('app-source-panel')).toBeNull();
      open(root);
      fixture.detectChanges();
      expect(root.querySelector('ui-dialog app-source-panel app-source-endpoints')).not.toBeNull();
    }
  });

  it('muestra el estado vacío solo cuando el filtro no coincide con ninguna fuente', async () => {
    const { fixture, root } = await render(false);
    expect(root.querySelector('ui-empty-state')).toBeNull();
    (fixture.componentInstance as unknown as { setQuery(v: string): void }).setQuery('zzz');
    fixture.detectChanges();
    expect(root.querySelectorAll('tbody ui-empty-state').length).toBe(1);
    expect(root.querySelector('tbody button.cell-link')).toBeNull();
  });

  it('el operador elige fuentes sin consultar el catálogo de administración', async () => {
    const { root, admin } = await render(true);
    expect(root.querySelector('tbody input[type=checkbox]')).not.toBeNull();
    expect(admin.length).toBe(0);
  });

  it('deshabilitar desde el panel marca la fila y la quita de las elegidas', async () => {
    const { fixture, controller, root } = await render(false);
    open(root);
    fixture.detectChanges();
    const disable = [...root.querySelectorAll('ui-dialog button')].find(
      (b) => b.textContent?.trim() === 'Deshabilitar',
    ) as HTMLButtonElement;
    disable.click();
    await new Promise((resolve) => setTimeout(resolve));
    controller.expectOne('/api/v1/admin/sources/pe-sunat').flush({ ...SOURCE, isActive: false });
    await new Promise((resolve) => setTimeout(resolve));
    fixture.detectChanges();
    expect(root.querySelector('tbody .badge.off')?.textContent).toContain('Deshabilitada');
    expect((root.querySelector('tbody input[type=checkbox]') as HTMLInputElement).checked).toBe(
      false,
    );
    expect(root.querySelector('.chosen')?.textContent).toContain('0 elegidas');
  });
});
