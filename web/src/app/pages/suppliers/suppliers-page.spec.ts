import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { expectNoA11yViolations } from '../../../testing/a11y';
import { stubLocalStorage } from '../../../testing/storage';
import { ConfirmService } from '../../core/ui/confirm.service';
import { ROW_ERRORS, SupplierImportDialog } from './supplier-import-dialog';
import { SuppliersPage } from './suppliers-page';

describe('SuppliersPage', () => {
  let controller: HttpTestingController;
  const ask = vi.fn();

  beforeEach(() => {
    stubLocalStorage();
    ask.mockReset().mockResolvedValue(true);
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideRouter([]),
        { provide: ConfirmService, useValue: { ask } },
      ],
    });
    controller = TestBed.inject(HttpTestingController);
  });

  afterEach(() => vi.unstubAllGlobals());

  const supplier = (id: string, status = 'Active', lastResult: unknown = null) => ({
    id,
    name: `Proveedor ${id}`,
    type: 'Company',
    country: 'PE',
    taxId: '20100000001',
    status,
    lastResult,
    createdAt: '2026-01-01T00:00:00Z',
    updatedAt: '2026-01-01T00:00:00Z',
  });
  const page = (content: unknown[]) => ({
    content,
    page: {
      number: 0,
      size: 10,
      totalElements: content.length,
      totalPages: 1,
      first: true,
      last: true,
    },
  });
  const settle = async (fixture: { detectChanges(): void }) => {
    await new Promise((resolve) => setTimeout(resolve));
    fixture.detectChanges();
  };

  const render = async (rows: unknown[]) => {
    const fixture = TestBed.createComponent(SuppliersPage);
    fixture.detectChanges();
    controller.expectOne((r) => r.url === '/api/v1/suppliers').flush(page(rows));
    await settle(fixture);
    return fixture;
  };

  it('lista los proveedores y enlaza el último resultado', async () => {
    const fixture = await render([
      supplier('1', 'Active', {
        screeningId: 's1',
        status: 'Completed',
        riskLevel: 'High',
        screenedAt: '2026-01-02T00:00:00Z',
      }),
      supplier('2'),
    ]);
    const root = fixture.nativeElement as HTMLElement;
    expect(root.querySelectorAll('tbody tr').length).toBe(2);
    expect(root.querySelector('a.badge')!.getAttribute('href')).toBe('/busquedas/s1');
    expect(root.textContent).toContain('Sin escanear');
    await expectNoA11yViolations(fixture);
  });

  it('abre el detalle desde el nombre y no ofrece la acción del ojo', async () => {
    const fixture = await render([supplier('1')]);
    const root = fixture.nativeElement as HTMLElement;
    expect(root.querySelector('[aria-label^="Ver detalle"]')).toBeNull();
    expect(root.querySelector('app-supplier-detail-drawer')).toBeNull();
    root.querySelector<HTMLButtonElement>('tbody td.name button.cell-link')!.click();
    await settle(fixture);
    expect(root.querySelector('app-supplier-detail-drawer')).not.toBeNull();
  });

  it('escanea los seleccionados con clave de idempotencia', async () => {
    const fixture = await render([supplier('1')]);
    const root = fixture.nativeElement as HTMLElement;
    root.querySelector<HTMLInputElement>('tbody input[type=checkbox]')!.click();
    fixture.detectChanges();
    const scan = [...root.querySelectorAll<HTMLButtonElement>('ui-toolbar button')].find((b) =>
      b.textContent!.includes('Escanear seleccionados'),
    )!;
    scan.click();
    const req = controller.expectOne('/api/v1/suppliers/screenings');
    expect(req.request.body).toEqual({ supplierIds: ['1'] });
    expect(req.request.headers.get('Idempotency-Key')).toBeTruthy();
    req.flush({ created: 1, screenings: [], failed: [], skipped: [] });
    await settle(fixture);
    controller.expectOne((r) => r.url === '/api/v1/suppliers').flush(page([supplier('1')]));
    await settle(fixture);
    expect(root.textContent).toContain('Se crearon 1 búsquedas');
  });

  it('archiva tras confirmar', async () => {
    const fixture = await render([supplier('1')]);
    fixture.nativeElement.querySelector('button[title=Archivar]').click();
    await settle(fixture);
    controller.expectOne('/api/v1/suppliers/1/archive').flush(supplier('1', 'Archived'));
    await settle(fixture);
    controller.expectOne((r) => r.url === '/api/v1/suppliers').flush(page([]));
    expect(ask).toHaveBeenCalled();
  });
  it('envía los filtros del inventario al servidor y exporta con ellos', async () => {
    const fixture = await render([supplier('1')]);
    const root = fixture.nativeElement as HTMLElement;
    root.querySelector<HTMLButtonElement>('.filter-trigger')!.click();
    fixture.detectChanges();
    const select = document.querySelector<HTMLSelectElement>('#sf-sector')!;
    select.value = 'Mining';
    select.dispatchEvent(new Event('change'));
    await new Promise((resolve) => setTimeout(resolve, 10));
    const req = controller.expectOne(
      (r) => r.url === '/api/v1/suppliers' && r.params.get('sector') === 'Mining',
    );
    req.flush(page([supplier('1')]));
    await settle(fixture);

    vi.stubGlobal('URL', { createObjectURL: () => 'blob:x', revokeObjectURL: () => undefined });
    [...root.querySelectorAll<HTMLButtonElement>('ui-toolbar button')]
      .find((b) => b.textContent!.includes('Exportar Excel'))!
      .click();
    controller
      .expectOne(
        (r) => r.url === '/api/v1/suppliers/export.xlsx' && r.params.get('sector') === 'Mining',
      )
      .flush(new Blob(['x']));
    await settle(fixture);
  });

  it('abre el historial de búsquedas del tercero con su paginador', async () => {
    const fixture = await render([supplier('1')]);
    const root = fixture.nativeElement as HTMLElement;
    root.querySelector<HTMLButtonElement>('button[aria-label^="Ver historial"]')!.click();
    fixture.detectChanges();
    controller
      .expectOne((r) => r.url === '/api/v1/suppliers/1/screenings')
      .flush({
        content: [
          {
            id: 's1',
            status: 'Completed',
            requestedAt: '2026-01-02T00:00:00Z',
            requestedBy: 'ana',
            origin: 'Manual',
          },
        ],
        page: { number: 0, size: 10, totalElements: 1, totalPages: 1, first: true, last: true },
      });
    await settle(fixture);
    expect(root.textContent).toContain('Historial de búsquedas');
    expect(root.querySelectorAll('[aria-label^="Descargar reporte PDF"]').length).toBe(1);
    await expectNoA11yViolations(fixture);
  });
});

describe('SupplierImportDialog', () => {
  it('traduce todos los códigos de error por fila', () => {
    for (const code of [
      'NAME_INVALID',
      'TYPE_INVALID',
      'COUNTRY_INVALID',
      'TAX_ID_INVALID',
      'TRADE_NAME_INVALID',
      'DOCUMENT_TYPE_INVALID',
      'THIRD_PARTY_TYPE_INVALID',
      'SECTOR_INVALID',
      'DUPLICATE_IN_FILE',
    ]) {
      expect(ROW_ERRORS[code]).toBeTruthy();
    }
  });

  it('muestra el resumen y los errores tras cargar', async () => {
    stubLocalStorage();
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    const controller = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(SupplierImportDialog);
    fixture.detectChanges();
    const file = new File(['x'], 'p.xlsx');
    const input = (fixture.nativeElement as HTMLElement).querySelector<HTMLInputElement>(
      '#supplier-file',
    )!;
    Object.defineProperty(input, 'files', { value: [file] });
    input.dispatchEvent(new Event('change'));
    controller.expectOne('/api/v1/suppliers/import').flush({
      id: 'i',
      fileName: 'p.xlsx',
      requestedBy: 'x',
      createdAt: '2026-01-01T00:00:00Z',
      totalRows: 2,
      created: 1,
      updated: 0,
      skipped: 0,
      errorCount: 1,
      errors: [{ row: 3, field: 'country', code: 'COUNTRY_INVALID', message: 'x' }],
    });
    await new Promise((resolve) => setTimeout(resolve));
    fixture.detectChanges();
    const text = (fixture.nativeElement as HTMLElement).textContent!;
    expect(text).toContain('1 nuevas');
    expect(text).toContain(ROW_ERRORS['COUNTRY_INVALID']);
    await expectNoA11yViolations(fixture);
  });
});
