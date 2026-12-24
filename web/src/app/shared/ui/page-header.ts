import { ChangeDetectionStrategy, Component, input } from '@angular/core';

/** Cabecera de página: título y descripción (contenido); las acciones (`<ui-toolbar actions>`) van debajo, a la izquierda. */
@Component({
  selector: 'ui-page-header',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="page-head">
      <div>
        <h1>{{ heading() }}</h1>
        <ng-content />
      </div>
    </div>
    <ng-content select="[actions]" />
  `,
  styles: `
    :host {
      display: block;
    }
  `,
})
export class PageHeader {
  readonly heading = input.required<string>();
}
