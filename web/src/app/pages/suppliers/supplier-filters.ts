import { ChangeDetectionStrategy, Component, computed, input, output } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { COUNTRIES } from '../../entities/countries';
import { DOCUMENT_TYPES_BY_COUNTRY } from '../../entities/document-types';
import { SECTORS, THIRD_PARTY_TYPES } from '../../entities/inventory';
import { RISK_LEVEL } from '../../entities/labels';
import type { SupplierFilter } from '../../entities/radar.models';
import { FilterBar, FilterDrawer, FilterField, SearchBox, activeFilters } from '../../shared/ui';

const EMPTY: Partial<SupplierFilter> = {
  q: '',
  status: '',
  hasFindings: '',
  country: '',
  documentType: '',
  thirdPartyType: '',
  sector: '',
  riskLevel: '',
};


const DOCUMENT_CODES = [
  ...new Set(
    Object.values(DOCUMENT_TYPES_BY_COUNTRY)
      .flat()
      .map((d) => d.code),
  ),
].sort();

/** Búsqueda y filtros del inventario de terceros; cada cambio se informa como un parche del filtro y se aplica al momento. */
@Component({
  selector: 'app-supplier-filters',
  imports: [FormsModule, FilterBar, FilterDrawer, FilterField, SearchBox],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <ui-filter-bar>
      <ui-search-box
        label="Buscar tercero"
        placeholder="Buscar por razón social, nombre comercial o documento"
        [value]="filter().q"
        (valueChange)="changed.emit({ q: $event })"
      />
      <ui-filter-drawer [count]="activeCount()" (cleared)="changed.emit(empty)">
        <ui-filter-field label="País" controlId="sf-country">
          <select
            id="sf-country"
            [ngModel]="filter().country"
            (ngModelChange)="pick('country', $event)"
          >
            <option value="">Todos los países</option>
            @for (c of countries; track c.code) {
              <option [value]="c.code">{{ c.name }}</option>
            }
          </select>
        </ui-filter-field>
        <ui-filter-field label="Tipo de documento" controlId="sf-document">
          <select
            id="sf-document"
            [ngModel]="filter().documentType"
            (ngModelChange)="pick('documentType', $event)"
          >
            <option value="">Todos los documentos</option>
            @for (code of documentCodes; track code) {
              <option [value]="code">{{ code }}</option>
            }
          </select>
        </ui-filter-field>
        <ui-filter-field label="Tipo de tercero" controlId="sf-type">
          <select
            id="sf-type"
            [ngModel]="filter().thirdPartyType"
            (ngModelChange)="pick('thirdPartyType', $event)"
          >
            <option value="">Todos los tipos de tercero</option>
            @for (t of thirdPartyTypes; track t[0]) {
              <option [value]="t[0]">{{ t[1] }}</option>
            }
          </select>
        </ui-filter-field>
        <ui-filter-field label="Sector" controlId="sf-sector">
          <select
            id="sf-sector"
            [ngModel]="filter().sector"
            (ngModelChange)="pick('sector', $event)"
          >
            <option value="">Todos los sectores</option>
            @for (s of sectors; track s[0]) {
              <option [value]="s[0]">{{ s[1] }}</option>
            }
          </select>
        </ui-filter-field>
        <ui-filter-field label="Estado de la relación" controlId="sf-status">
          <select
            id="sf-status"
            [ngModel]="filter().status"
            (ngModelChange)="pick('status', $event)"
          >
            <option value="">Todos los estados</option>
            <option value="Active">Activos</option>
            <option value="Archived">Inactivos</option>
          </select>
        </ui-filter-field>
        <ui-filter-field label="Nivel de riesgo" controlId="sf-risk">
          <select
            id="sf-risk"
            [ngModel]="filter().riskLevel"
            (ngModelChange)="pick('riskLevel', $event)"
          >
            <option value="">Todos los niveles de riesgo</option>
            @for (r of risks; track r[0]) {
              <option [value]="r[0]">{{ r[1].label }}</option>
            }
          </select>
        </ui-filter-field>
        <ui-filter-field label="Coincidencias" controlId="sf-findings">
          <select
            id="sf-findings"
            [ngModel]="filter().hasFindings"
            (ngModelChange)="pick('hasFindings', $event)"
          >
            <option value="">Con o sin coincidencias</option>
            <option value="true">Con coincidencias</option>
            <option value="false">Sin coincidencias</option>
          </select>
        </ui-filter-field>
      </ui-filter-drawer>
    </ui-filter-bar>
  `,
})
export class SupplierFilters {
  readonly filter = input.required<SupplierFilter>();
  readonly changed = output<Partial<SupplierFilter>>();

  protected readonly empty = EMPTY;
  protected readonly countries = COUNTRIES;
  protected readonly documentCodes = DOCUMENT_CODES;
  protected readonly thirdPartyTypes = Object.entries(THIRD_PARTY_TYPES);
  protected readonly sectors = Object.entries(SECTORS);
  protected readonly risks = Object.entries(RISK_LEVEL);
  /** Filtros del panel en uso; la búsqueda por texto no cuenta porque ya se ve en su cuadro. */
  protected readonly activeCount = computed(() => {
    const { q: _q, ...drawer } = this.filter();
    return activeFilters(Object.values(drawer));
  });

  protected pick(key: keyof SupplierFilter, value: string): void {
    this.changed.emit({ [key]: value });
  }
}