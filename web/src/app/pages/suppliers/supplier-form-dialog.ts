import {
  ChangeDetectionStrategy,
  Component,
  OnInit,
  computed,
  input,
  output,
  signal,
} from '@angular/core';
import { FormsModule } from '@angular/forms';
import { documentTypesFor } from '../../entities/document-types';
import { SECTORS, THIRD_PARTY_TYPES } from '../../entities/inventory';
import { CountrySelect, Dialog } from '../../shared/ui';
import type { Supplier, SupplierInput, SubjectType } from '../../entities/radar.models';

/** Diálogo para crear o editar un tercero: los datos de la búsqueda y los del inventario. */
@Component({
  selector: 'app-supplier-form-dialog',
  imports: [FormsModule, Dialog, CountrySelect],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <ui-dialog labelledBy="supplier-form-title" (closed)="cancelled.emit()">
      <h2 id="supplier-form-title">{{ supplier() ? 'Editar tercero' : 'Agregar tercero' }}</h2>
      <form class="form" (ngSubmit)="submit()">
        <div class="field">
          <label for="supplier-name">Razón social</label>
          <input
            id="supplier-name"
            name="name"
            [ngModel]="name()"
            (ngModelChange)="name.set($event)"
            maxlength="300"
            required
          />
        </div>
        <div class="field">
          <label for="supplier-type">Tipo de persona</label>
          <select
            id="supplier-type"
            name="type"
            [ngModel]="type()"
            (ngModelChange)="type.set($event)"
          >
            <option value="Company">Persona jurídica</option>
            <option value="Person">Persona natural</option>
          </select>
        </div>
        <div class="field">
          <label for="supplier-country">País</label>
          <ui-country-select inputId="supplier-country" [required]="true" [(value)]="country" />
        </div>
        <div class="field">
          <label for="supplier-doc-type">Tipo de documento</label>
          <select
            id="supplier-doc-type"
            name="documentType"
            [ngModel]="documentType()"
            (ngModelChange)="documentType.set($event)"
          >
            <option value="">Sin especificar</option>
            @for (d of documentTypes(); track d.code) {
              <option [value]="d.code">{{ d.label }}</option>
            }
          </select>
        </div>
        <div class="field">
          <label for="supplier-tax-id">Número de documento (RUC, NIF, RUT u otro)</label>
          <input
            id="supplier-tax-id"
            name="taxId"
            [ngModel]="taxId()"
            (ngModelChange)="taxId.set($event)"
            maxlength="50"
            autocomplete="off"
          />
        </div>
        <div class="field">
          <label for="supplier-trade-name">Nombre comercial</label>
          <input
            id="supplier-trade-name"
            name="tradeName"
            [ngModel]="tradeName()"
            (ngModelChange)="tradeName.set($event)"
            maxlength="300"
          />
        </div>
        <div class="field">
          <label for="supplier-third-party">Tipo de tercero</label>
          <select
            id="supplier-third-party"
            name="thirdPartyType"
            [ngModel]="thirdPartyType()"
            (ngModelChange)="thirdPartyType.set($event)"
          >
            <option value="">Sin especificar</option>
            @for (t of thirdPartyTypes; track t[0]) {
              <option [value]="t[0]">{{ t[1] }}</option>
            }
          </select>
        </div>
        <div class="field">
          <label for="supplier-sector">Sector</label>
          <select
            id="supplier-sector"
            name="sector"
            [ngModel]="sector()"
            (ngModelChange)="sector.set($event)"
          >
            <option value="">Sin especificar</option>
            @for (s of sectors; track s[0]) {
              <option [value]="s[0]">{{ s[1] }}</option>
            }
          </select>
        </div>
        <div class="bar">
          <button type="button" class="btn" (click)="cancelled.emit()">Cancelar</button>
          <button type="submit" class="btn primary" [disabled]="!valid() || busy()">Guardar</button>
        </div>
      </form>
    </ui-dialog>
  `,
})
export class SupplierFormDialog implements OnInit {
  readonly supplier = input<Supplier | null>(null);
  readonly busy = input(false);
  readonly saved = output<SupplierInput>();
  readonly cancelled = output<void>();

  protected readonly name = signal('');
  protected readonly type = signal<SubjectType>('Company');
  protected readonly country = signal('');
  protected readonly taxId = signal('');
  protected readonly tradeName = signal('');
  protected readonly documentType = signal('');
  protected readonly thirdPartyType = signal('');
  protected readonly sector = signal('');
  protected readonly thirdPartyTypes = Object.entries(THIRD_PARTY_TYPES);
  protected readonly sectors = Object.entries(SECTORS);
  protected readonly documentTypes = computed(() =>
    this.country().length === 2 ? documentTypesFor(this.country(), this.type()) : [],
  );

  ngOnInit(): void {
    const s = this.supplier();
    if (s) {
      this.name.set(s.name);
      this.type.set(s.type);
      this.country.set(s.country);
      this.taxId.set(s.taxId ?? '');
      this.tradeName.set(s.tradeName ?? '');
      this.documentType.set(s.documentType ?? '');
      this.thirdPartyType.set(s.thirdPartyType ?? '');
      this.sector.set(s.sector ?? '');
    }
  }

  protected valid(): boolean {
    return this.name().trim().length > 0 && this.country().length === 2;
  }

  protected submit(): void {
    if (!this.valid()) return;
    this.saved.emit({
      name: this.name().trim(),
      type: this.type(),
      country: this.country(),
      taxId: this.taxId().trim() || null,
      tradeName: this.tradeName().trim() || null,
      documentType: this.documentType() || null,
      thirdPartyType: this.thirdPartyType() || null,
      sector: this.sector() || null,
    });
  }
}
