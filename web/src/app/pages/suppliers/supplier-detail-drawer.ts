import { ChangeDetectionStrategy, Component, input, output } from '@angular/core';
import { FechaPipe } from '../../core/format/radar-date';
import { countryName } from '../../entities/countries';
import { documentTypeLabel } from '../../entities/document-types';
import { SECTORS, THIRD_PARTY_TYPES, catalogLabel } from '../../entities/inventory';
import { RISK_LEVEL, SUBJECT_TYPE, label } from '../../entities/labels';
import type { Supplier } from '../../entities/radar.models';
import { Dialog } from '../../shared/ui';

/** Diálogo con todos los datos de un tercero. */
@Component({
  selector: 'app-supplier-detail-drawer',
  imports: [Dialog, FechaPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <ui-dialog [heading]="supplier().name" width="min(640px, 100%)" (closed)="closed.emit()">
      <dl class="details">
        <dt>Razón social</dt>
        <dd>{{ supplier().name }}</dd>
        <dt>Nombre comercial</dt>
        <dd>{{ supplier().tradeName || '—' }}</dd>
        <dt>Tipo de persona</dt>
        <dd>{{ typeLabel() }}</dd>
        <dt>País</dt>
        <dd>{{ country() }}</dd>
        <dt>Tipo de documento</dt>
        <dd>{{ documentType() }}</dd>
        <dt>Número de documento</dt>
        <dd>{{ supplier().taxId || '—' }}</dd>
        <dt>Tipo de tercero</dt>
        <dd>{{ thirdPartyType() }}</dd>
        <dt>Sector</dt>
        <dd>{{ sector() }}</dd>
        <dt>Estado de la relación</dt>
        <dd>{{ supplier().status === 'Active' ? 'Activo' : 'Inactivo' }}</dd>
        <dt>N.° de coincidencias</dt>
        <dd>{{ supplier().matchCount ?? '—' }}</dd>
        <dt>Nivel de riesgo</dt>
        <dd>{{ risk() }}</dd>
        <dt>Frecuencia de revisión</dt>
        <dd>{{ supplier().reviewFrequency || '—' }}</dd>
        <dt>Última búsqueda</dt>
        <dd>
          {{ supplier().lastResult ? (supplier().lastResult!.screenedAt | fecha) : 'Sin escanear' }}
        </dd>
        <dt>Agregado</dt>
        <dd>{{ supplier().createdAt | fecha }}</dd>
        <dt>Última actualización</dt>
        <dd>{{ supplier().updatedAt | fecha }}</dd>
      </dl>
      <div class="bar">
        <button type="button" class="btn" (click)="closed.emit()">Cerrar</button>
      </div>
    </ui-dialog>
  `,
})
export class SupplierDetailDrawer {
  readonly supplier = input.required<Supplier>();
  readonly closed = output<void>();

  protected typeLabel = () => SUBJECT_TYPE[this.supplier().type];
  protected country = () => countryName(this.supplier().country);
  protected documentType = () =>
    this.supplier().documentType ? documentTypeLabel(this.supplier().documentType) : '—';
  protected thirdPartyType = () => catalogLabel(THIRD_PARTY_TYPES, this.supplier().thirdPartyType);
  protected sector = () => catalogLabel(SECTORS, this.supplier().sector);
  protected risk = () => {
    const level = this.supplier().lastResult?.riskLevel;
    return level ? label(RISK_LEVEL, level) : 'Sin búsqueda';
  };
}
