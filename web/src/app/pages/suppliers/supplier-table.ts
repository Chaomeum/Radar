import { ChangeDetectionStrategy, Component, input, output } from '@angular/core';
import { RouterLink } from '@angular/router';
import { FechaPipe } from '../../core/format/radar-date';
import { countryName } from '../../entities/countries';
import { documentTypeLabel } from '../../entities/document-types';
import { SECTORS, THIRD_PARTY_TYPES, catalogLabel } from '../../entities/inventory';
import { RISK_LEVEL, SCREENING_STATUS, label, tone } from '../../entities/labels';
import type { Supplier } from '../../entities/radar.models';
import { RowAction, RowActions } from '../../shared/ui';

/** Tabla del inventario de terceros con las acciones de cada fila. */
@Component({
  selector: 'app-supplier-table',
  imports: [RouterLink, FechaPipe, RowAction, RowActions],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <!-- no-pager: la página que la contiene pagina las filas con ui-pager -->
    <div class="scroll">
      <table aria-label="Terceros">
        <thead>
          <tr>
            <th scope="col"><span class="sr-only">Seleccionar</span></th>
            <th scope="col">Razón social</th>
            <th scope="col">País</th>
            <th scope="col">Tipo de documento</th>
            <th scope="col">Número de documento</th>
            <th scope="col">Tipo de tercero</th>
            <th scope="col">Sector</th>
            <th scope="col">Estado de la relación</th>
            <th scope="col">N.° de coincidencias</th>
            <th scope="col">Nivel de riesgo</th>
            <th scope="col">Frecuencia de revisión</th>
            <th scope="col">Última actualización</th>
            <th scope="col" class="actions">Acciones</th>
          </tr>
        </thead>
        <tbody>
          @for (row of rows(); track row.id) {
            <tr>
              <td>
                <input
                  type="checkbox"
                  [attr.aria-label]="'Seleccionar ' + row.name"
                  [checked]="selected().has(row.id)"
                  [disabled]="row.status === 'Archived'"
                  (change)="toggled.emit(row.id)"
                />
              </td>
              <td class="name">
                <button
                  type="button"
                  class="cell-link"
                  aria-haspopup="dialog"
                  (click)="detail.emit(row)"
                >
                  <strong>{{ row.name }}</strong>
                </button>
              </td>
              <td>{{ countryName(row.country) }}</td>
              <td>{{ documentType(row) }}</td>
              <td class="muted">{{ row.taxId || '—' }}</td>
              <td>{{ thirdPartyType(row) }}</td>
              <td>{{ sector(row) }}</td>
              <td>
                <span class="badge" [class]="row.status === 'Active' ? 'success' : 'neutral'">{{
                  row.status === 'Active' ? 'Activo' : 'Inactivo'
                }}</span>
              </td>
              <td>{{ row.matchCount ?? '—' }}</td>
              <td>
                @if (row.lastResult; as last) {
                  <a
                    [routerLink]="['/busquedas', last.screeningId]"
                    class="badge"
                    [class]="resultTone(last)"
                    >{{ resultLabel(last) }}</a
                  >
                } @else {
                  <span class="muted">Sin escanear</span>
                }
              </td>
              <td>{{ row.reviewFrequency || '—' }}</td>
              <td class="muted">{{ updatedAt(row) | fecha }}</td>
              <td class="actions">
                <ui-row-actions [label]="'Acciones de ' + row.name">
                  <!-- Siempre presente (deshabilitada si falta) para que los iconos queden alineados entre filas. -->
                  <ui-row-action
                    icon="result"
                    label="Ver resultado"
                    hint="Aún no se ha escaneado"
                    [ariaLabel]="'Ver resultado de ' + row.name"
                    [link]="['/busquedas', row.lastResult?.screeningId]"
                    [disabled]="!row.lastResult"
                  />
                  <ui-row-action
                    icon="search"
                    label="Nueva búsqueda"
                    hint="Restaura el tercero para buscarlo"
                    [ariaLabel]="'Realizar nueva búsqueda de ' + row.name"
                    [disabled]="row.status === 'Archived'"
                    (run)="search.emit(row)"
                  />
                  <ui-row-action
                    icon="history"
                    label="Historial"
                    [ariaLabel]="'Ver historial de búsquedas de ' + row.name"
                    (run)="history.emit(row)"
                  />
                  <ui-row-action
                    icon="edit"
                    label="Editar"
                    [ariaLabel]="'Editar ' + row.name"
                    (run)="edit.emit(row)"
                  />
                  @if (row.status === 'Active') {
                    <ui-row-action
                      icon="disable"
                      label="Archivar"
                      [ariaLabel]="'Archivar ' + row.name"
                      (run)="archive.emit(row)"
                    />
                  } @else {
                    <ui-row-action
                      icon="enable"
                      label="Restaurar"
                      [ariaLabel]="'Restaurar ' + row.name"
                      (run)="restore.emit(row)"
                    />
                  }
                </ui-row-actions>
              </td>
            </tr>
          }
        </tbody>
      </table>
    </div>
  `,
})
export class SupplierTable {
  readonly rows = input.required<readonly Supplier[]>();
  readonly selected = input.required<ReadonlySet<string>>();
  readonly toggled = output<string>();
  readonly detail = output<Supplier>();
  readonly search = output<Supplier>();
  readonly history = output<Supplier>();
  readonly edit = output<Supplier>();
  readonly archive = output<Supplier>();
  readonly restore = output<Supplier>();

  protected readonly countryName = countryName;

  protected documentType(row: Supplier): string {
    return documentTypeLabel(row.documentType);
  }

  protected thirdPartyType(row: Supplier): string {
    return catalogLabel(THIRD_PARTY_TYPES, row.thirdPartyType);
  }

  protected sector(row: Supplier): string {
    return catalogLabel(SECTORS, row.sector);
  }

  protected updatedAt(row: Supplier): string {
    const last = row.lastResult?.screenedAt;
    return last && last > row.updatedAt ? last : row.updatedAt;
  }

  protected resultLabel(last: NonNullable<Supplier['lastResult']>): string {
    return last.riskLevel
      ? label(RISK_LEVEL, last.riskLevel)
      : label(SCREENING_STATUS, last.status);
  }

  protected resultTone(last: NonNullable<Supplier['lastResult']>): string {
    return last.riskLevel ? tone(RISK_LEVEL, last.riskLevel) : tone(SCREENING_STATUS, last.status);
  }
}
