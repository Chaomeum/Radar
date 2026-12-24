import { ChangeDetectionStrategy, Component, input } from '@angular/core';

/** Tarjeta de un filtro dentro de `ui-filter-drawer`: etiqueta y el control (select, fecha, texto…) como contenido. */
@Component({
  selector: 'ui-filter-field',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <label class="label" [attr.for]="controlId()">{{ label() }}</label>
    <ng-content />
  `,
  styles: `
    :host {
      display: grid;
      gap: var(--space-2);
      padding: var(--space-3) var(--space-4);
      border: 1px solid var(--border);
      border-radius: var(--radius-lg);
      background: var(--surface);
    }
    .label {
      font-size: 0.8125rem;
      font-weight: 600;
      color: var(--muted);
    }
    :host ::ng-deep :is(select, input:not([type='checkbox'], [type='radio']), ui-search-box, ui-country-select) {
      width: 100%;
    }
  `,
})
export class FilterField {
  readonly label = input.required<string>();
  /** `id` del control, para enlazarlo con la etiqueta. */
  readonly controlId = input.required<string>();
}
