import { ChangeDetectionStrategy, Component, input, model } from '@angular/core';
import { COUNTRIES } from '../../entities/countries';

/**
 * Lista desplegable de países ISO 3166-1 alfa-2 con el nombre en español. El valor (`[(value)]`) es el código.
 * Es un `<select>` nativo: se puede escribir la inicial para saltar al país y funciona con lector de pantalla.
 */
@Component({
  selector: 'ui-country-select',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <select
      [id]="inputId()"
      [name]="inputId()"
      [required]="required()"
      [value]="value()"
      (change)="value.set($any($event.target).value)"
    >
      <option value="" [selected]="!value()">Selecciona un país</option>
      @for (c of countries; track c.code) {
        <option [value]="c.code" [selected]="c.code === value()">{{ c.name }} ({{ c.code }})</option>
      }
    </select>
  `,
  styles: `
    :host {
      display: block;
    }
    select {
      width: 100%;
    }
  `,
})
export class CountrySelect {
  /** Código ISO alfa-2 elegido; vacío si aún no se eligió. */
  readonly value = model('');
  /** `id` del `<select>`, para enlazarlo con su `<label for>`. */
  readonly inputId = input.required<string>();
  readonly required = input(false);

  protected readonly countries = COUNTRIES;
}
