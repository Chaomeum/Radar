import { Component, effect, inject, signal, untracked } from '@angular/core';
import { RadarApi, type UiError, uiError } from '../../core/api/radar-api';
import { TenantService } from '../../core/tenant/tenant.service';
import { ConfirmService } from '../../core/ui/confirm.service';
import { ErrorBanner } from '../../core/ui/error-banner';
import type {
  Supplier,
  SupplierFilter,
  SupplierInput,
  SupplierPage,
} from '../../entities/radar.models';
import {
  EmptyState,
  Icon,
  LatestRequest,
  PageHeader,
  Pager,
  Toolbar,
  rangeLabel,
} from '../../shared/ui';
import { SupplierDetailDrawer } from './supplier-detail-drawer';
import { SupplierFilters } from './supplier-filters';
import { SupplierHistoryDialog } from './supplier-history-dialog';
import { SupplierTable } from './supplier-table';
import { SupplierFormDialog } from './supplier-form-dialog';
import { SupplierImportDialog } from './supplier-import-dialog';

/** Inventario de terceros del cliente elegido: carga por Excel, alta manual y escaneo en lote. */
@Component({
  selector: 'app-suppliers-page',
  imports: [
    ErrorBanner,
    PageHeader,
    EmptyState,
    Icon,
    Pager,
    Toolbar,
    SupplierFilters,
    SupplierTable,
    SupplierDetailDrawer,
    SupplierHistoryDialog,
    SupplierFormDialog,
    SupplierImportDialog,
  ],
  template: `
    <ui-page-header heading="Terceros">
      <p>
        El inventario de terceros de {{ tenant.currentName() }}: datos, riesgo y frecuencia de
        revisión.
      </p>
      <ui-toolbar actions>
        <button type="button" class="btn primary" (click)="editing.set('new')">
          <ui-icon name="add" /> Agregar tercero
        </button>
        <button type="button" class="btn" (click)="importing.set(true)">
          <ui-icon name="upload" /> Cargar Excel
        </button>
        <button type="button" class="btn" [disabled]="exporting()" (click)="exportExcel()">
          <ui-icon name="download" /> Exportar Excel
        </button>
        <button
          type="button"
          class="btn"
          [disabled]="!selected().size || scanning()"
          (click)="scan(false)"
        >
          <ui-icon name="scan" /> Escanear seleccionados ({{ selected().size }})
        </button>
        <button type="button" class="btn" [disabled]="scanning()" (click)="scan(true)">
          <ui-icon name="scan" /> Escanear todos
        </button>
      </ui-toolbar>
    </ui-page-header>

    @if (error(); as failure) {
      <app-error-banner [error]="failure" [retryable]="true" (retry)="refresh()" />
    }
    @if (notice(); as text) {
      <p class="alert" role="status">{{ text }}</p>
    }

    <app-supplier-filters [filter]="filter()" (changed)="setFilter($event)" />
    <div class="table-card">
      @if (loading()) {
        <ui-empty-state [live]="true">Cargando…</ui-empty-state>
      } @else if (!data()?.content?.length) {
        <ui-empty-state>Aún no hay terceros. Carga un Excel o agrega uno.</ui-empty-state>
      } @else {
        <app-supplier-table
          [rows]="data()!.content"
          [selected]="selected()"
          (toggled)="toggle($event)"
          (detail)="detail.set($event)"
          (search)="searchOne($event)"
          (history)="history.set($event)"
          (edit)="editing.set($event)"
          (archive)="archive($event)"
          (restore)="restore($event)"
        />
        <ui-pager
          [label]="rangeLabel()"
          [page]="data()!.page.number"
          [pages]="data()!.page.totalPages"
          [size]="size()"
          (sizeChange)="onSize($event)"
          (step)="go($event)"
        />
      }
    </div>

    @if (editing(); as target) {
      <app-supplier-form-dialog
        [supplier]="target === 'new' ? null : target"
        [busy]="saving()"
        (saved)="save(target, $event)"
        (cancelled)="editing.set(null)"
      />
    }
    @if (detail(); as target) {
      <app-supplier-detail-drawer [supplier]="target" (closed)="detail.set(null)" />
    }
    @if (history(); as target) {
      <app-supplier-history-dialog [supplier]="target" (closed)="history.set(null)" />
    }
    @if (importing()) {
      <app-supplier-import-dialog (imported)="refresh()" (closed)="importing.set(false)" />
    }
  `,
})
export class SuppliersPage {
  private readonly api = inject(RadarApi);
  private readonly confirm = inject(ConfirmService);
  protected readonly tenant = inject(TenantService);

  protected readonly size = signal(10);
  protected readonly filter = signal<SupplierFilter>({
    q: '',
    status: '',
    hasFindings: '',
    country: '',
    documentType: '',
    thirdPartyType: '',
    sector: '',
    riskLevel: '',
  });
  protected readonly data = signal<SupplierPage | null>(null);
  protected readonly loading = signal(true);
  protected readonly error = signal<UiError | null>(null);
  protected readonly notice = signal<string | null>(null);
  protected readonly selected = signal<ReadonlySet<string>>(new Set());
  protected readonly editing = signal<Supplier | 'new' | null>(null);
  protected readonly detail = signal<Supplier | null>(null);
  protected readonly history = signal<Supplier | null>(null);
  protected readonly exporting = signal(false);
  protected readonly importing = signal(false);
  protected readonly saving = signal(false);
  protected readonly scanning = signal(false);
  private readonly latest = new LatestRequest();

  constructor() {
    effect(() => {
      this.tenant.current();
      untracked(() => {
        this.selected.set(new Set());
        void this.load(0);
      });
    });
  }

  protected setFilter(patch: Partial<SupplierFilter>): void {
    this.filter.update((f) => ({ ...f, ...patch }));
    void this.load(0);
  }

  protected toggle(id: string): void {
    this.selected.update((s) => {
      const next = new Set(s);
      if (!next.delete(id)) next.add(id);
      return next;
    });
  }

  protected onSize(size: number): void {
    this.size.set(size);
    void this.load(0);
  }

  protected rangeLabel(): string {
    const page = this.data()?.page;
    return rangeLabel(
      page ? page.number * page.size : 0,
      page?.size ?? 0,
      page?.totalElements ?? 0,
      'terceros',
    );
  }

  protected refresh(): void {
    void this.load(this.data()?.page.number ?? 0);
  }

  protected go(delta: -1 | 1): void {
    void this.load((this.data()?.page.number ?? 0) + delta);
  }

  protected async save(target: Supplier | 'new', input: SupplierInput): Promise<void> {
    this.saving.set(true);
    this.error.set(null);
    try {
      if (target === 'new') await this.api.createSupplier(input);
      else await this.api.updateSupplier(target.id, input);
      this.editing.set(null);
      await this.load(this.data()?.page.number ?? 0);
    } catch (e) {
      this.error.set(uiError(e));
      this.editing.set(null);
    } finally {
      this.saving.set(false);
    }
  }

  protected async archive(row: Supplier): Promise<void> {
    const ok = await this.confirm.ask({
      title: 'Archivar tercero',
      message: `«${row.name}» dejará de aparecer entre los activos y no se escaneará en lote.`,
      confirmLabel: 'Archivar',
    });
    if (ok) await this.setStatus(row, 'Archived');
  }

  protected restore(row: Supplier): Promise<void> {
    return this.setStatus(row, 'Active');
  }

  protected async searchOne(row: Supplier): Promise<void> {
    this.scanning.set(true);
    this.error.set(null);
    this.notice.set(null);
    try {
      const result = await this.api.screenSuppliers({ supplierIds: [row.id] }, crypto.randomUUID());
      this.notice.set(
        result.created
          ? `Se creó la búsqueda de «${row.name}».`
          : `No se pudo crear la búsqueda de «${row.name}».`,
      );
      await this.load(this.data()?.page.number ?? 0);
    } catch (e) {
      this.error.set(uiError(e));
    } finally {
      this.scanning.set(false);
    }
  }

  protected async exportExcel(): Promise<void> {
    this.exporting.set(true);
    this.error.set(null);
    try {
      const url = URL.createObjectURL(await this.api.exportSuppliers(this.filter()));
      const anchor = document.createElement('a');
      anchor.href = url;
      anchor.download = 'inventario-terceros.xlsx';
      anchor.click();
      URL.revokeObjectURL(url);
    } catch (e) {
      this.error.set(uiError(e));
    } finally {
      this.exporting.set(false);
    }
  }

  protected async scan(all: boolean): Promise<void> {
    this.scanning.set(true);
    this.error.set(null);
    this.notice.set(null);
    try {
      const key = crypto.randomUUID();
      const result = await this.api.screenSuppliers(
        all ? { all: true } : { supplierIds: [...this.selected()] },
        key,
      );
      this.notice.set(
        `Se crearon ${result.created} búsquedas` +
          (result.failed.length ? ` y ${result.failed.length} no se pudieron crear.` : '.'),
      );
      this.selected.set(new Set());
      await this.load(this.data()?.page.number ?? 0);
    } catch (e) {
      this.error.set(uiError(e));
    } finally {
      this.scanning.set(false);
    }
  }

  private async setStatus(row: Supplier, status: 'Active' | 'Archived'): Promise<void> {
    try {
      await this.api.setSupplierStatus(row.id, status);
      await this.load(this.data()?.page.number ?? 0);
    } catch (e) {
      this.error.set(uiError(e));
    }
  }

  private async load(page: number): Promise<void> {
    this.loading.set(true);
    this.error.set(null);
    try {
      const result = await this.latest.run((signal) =>
        this.api.suppliers(page, this.size(), this.filter(), signal),
      );
      if (result) {
        this.data.set(result);
        this.loading.set(false);
      }
    } catch (e) {
      this.error.set(uiError(e));
      this.loading.set(false);
    }
  }
}