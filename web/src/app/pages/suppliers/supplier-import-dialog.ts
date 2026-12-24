import {
  ChangeDetectionStrategy,
  Component,
  computed,
  inject,
  output,
  signal,
} from '@angular/core';
import { RadarApi, type UiError, uiError } from '../../core/api/radar-api';
import { ErrorBanner } from '../../core/ui/error-banner';
import { Dialog, Pager, PagingState } from '../../shared/ui';
import type { SupplierImport } from '../../entities/radar.models';

/** Mensajes en español de los códigos de error por fila que devuelve la carga. */
export const ROW_ERRORS: Record<string, string> = {
  NAME_INVALID: 'El nombre está vacío o es demasiado largo.',
  TYPE_INVALID: 'El tipo de persona debe ser Persona jurídica o Persona natural.',
  COUNTRY_INVALID: 'El país no es un nombre conocido ni un código ISO de dos letras.',
  TRADE_NAME_INVALID: 'El nombre comercial es demasiado largo.',
  DOCUMENT_TYPE_INVALID: 'El tipo de documento no es válido.',
  THIRD_PARTY_TYPE_INVALID: 'El tipo de tercero debe ser Proveedor, Cliente, Socio u Otro.',
  SECTOR_INVALID: 'El sector no está en la lista.',
  TAX_ID_INVALID: 'El documento fiscal tiene caracteres o longitud no válidos.',
  DUPLICATE_IN_FILE: 'La fila está repetida en el archivo.',
};

/** Diálogo de carga de proveedores desde Excel: arrastrar o elegir el archivo y ver el resumen con errores por fila. */
@Component({
  selector: 'app-supplier-import-dialog',
  imports: [Dialog, ErrorBanner, Pager],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <ui-dialog labelledBy="supplier-import-title" width="min(720px, 100%)" (closed)="closed.emit()">
      <h2 id="supplier-import-title">Cargar terceros desde Excel</h2>
      <p class="muted">
        El archivo .xlsx debe tener las columnas razón social, tipo de persona, país y número de
        documento; opcionalmente nombre comercial, tipo de documento, tipo de tercero y sector
        (también se aceptan name, type, country y taxId). El tipo de persona es Persona jurídica o
        Persona natural (también se acepta Empresa o Persona) y el país, su nombre o su código ISO.
        <button type="button" class="btn" (click)="template()">Descargar plantilla</button>
      </p>
      @if (error(); as failure) {
        <app-error-banner [error]="failure" />
      }
      @if (!result()) {
        <div
          class="drop"
          [class.over]="over()"
          (dragover)="$event.preventDefault(); over.set(true)"
          (dragleave)="over.set(false)"
          (drop)="onDrop($event)"
        >
          <p>Arrastra aquí el archivo o elígelo.</p>
          <label for="supplier-file" class="btn">Elegir archivo .xlsx</label>
          <input
            id="supplier-file"
            class="visually-hidden"
            type="file"
            accept=".xlsx,application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"
            (change)="onPick($event)"
          />
        </div>
        @if (busy()) {
          <p role="status">Cargando…</p>
        }
      } @else {
        <p role="status">
          <strong>{{ result()!.fileName }}</strong>: {{ result()!.totalRows }} filas —
          {{ result()!.created }} nuevas, {{ result()!.updated }} actualizadas,
          {{ result()!.skipped }} sin cambios, {{ result()!.errorCount }} con error.
        </p>
        @if (result()!.errors.length) {
          <div class="scroll">
            <table aria-label="Errores por fila">
              <thead>
                <tr>
                  <th scope="col">Fila</th>
                  <th scope="col">Campo</th>
                  <th scope="col">Problema</th>
                </tr>
              </thead>
              <tbody>
                @for (e of errorsPage().rows; track $index) {
                  <tr>
                    <td>{{ e.row }}</td>
                    <td>{{ e.field || '—' }}</td>
                    <td>{{ rowError(e.code) }}</td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
          <ui-pager
            [label]="errorsPage().label"
            [page]="errorsPage().page"
            [pages]="errorsPage().pages"
            [size]="errorsPage().size"
            (sizeChange)="paging.setSize('errors', $event)"
            (step)="paging.step('errors', $event, errorsPage())"
          />
        }
      }
      <div class="bar">
        <button type="button" class="btn primary" (click)="closed.emit()">Cerrar</button>
      </div>
    </ui-dialog>
  `,
  styles: `
    .drop {
      display: grid;
      gap: var(--space-2);
      justify-items: center;
      padding: var(--space-5);
      border: 2px dashed var(--border);
      border-radius: var(--radius-md);
    }
    .drop.over {
      border-color: var(--primary);
      background: var(--surface-2);
    }
    .visually-hidden {
      position: absolute;
      width: 1px;
      height: 1px;
      overflow: hidden;
      clip: rect(0 0 0 0);
    }
  `,
})
export class SupplierImportDialog {
  private readonly api = inject(RadarApi);

  readonly closed = output<void>();
  readonly imported = output<void>();

  protected readonly over = signal(false);
  protected readonly busy = signal(false);
  protected readonly result = signal<SupplierImport | null>(null);
  protected readonly error = signal<UiError | null>(null);
  protected readonly paging = new PagingState();
  protected readonly errorsPage = computed(() =>
    this.paging.view('errors', this.result()?.errors ?? [], 'errores'),
  );

  protected rowError(code: string): string {
    return ROW_ERRORS[code] ?? code;
  }

  protected onPick(event: Event): void {
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0];
    input.value = '';
    if (file) void this.upload(file);
  }

  protected onDrop(event: DragEvent): void {
    event.preventDefault();
    this.over.set(false);
    const file = event.dataTransfer?.files?.[0];
    if (file) void this.upload(file);
  }

  protected async template(): Promise<void> {
    try {
      const blob = await this.api.suppliersTemplate();
      const url = URL.createObjectURL(blob);
      const link = document.createElement('a');
      link.href = url;
      link.download = 'plantilla-proveedores.xlsx';
      link.click();
      URL.revokeObjectURL(url);
    } catch (e) {
      this.error.set(uiError(e));
    }
  }

  private async upload(file: File): Promise<void> {
    this.error.set(null);
    if (!file.name.toLowerCase().endsWith('.xlsx')) {
      this.error.set({
        message: 'Solo se admiten archivos Excel (.xlsx).',
        status: null,
        traceId: null,
      });
      return;
    }
    this.busy.set(true);
    this.paging.reset('errors');
    try {
      this.result.set(await this.api.importSuppliers(file));
      this.imported.emit();
    } catch (e) {
      this.error.set(uiError(e));
    } finally {
      this.busy.set(false);
    }
  }
}
