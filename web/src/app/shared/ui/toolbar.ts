import { ChangeDetectionStrategy, Component, input } from '@angular/core';

/**
 * Fila de botones de acción de una página: alineada a la izquierda, con salto de línea en pantallas angostas.
 * La acción principal lleva `.btn primary` (amarillo) y las demás `.btn`, con un `<ui-icon>` al inicio.
 */
@Component({
  selector: 'ui-toolbar',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { role: 'group', '[attr.aria-label]': 'label()' },
  template: `<ng-content />`,
  styles: `
    :host {
      display: flex;
      flex-wrap: wrap;
      align-items: center;
      gap: var(--space-2);
      margin-bottom: var(--space-4);
    }
    @media (max-width: 600px) {
      :host ::ng-deep > .btn {
        flex: 1 1 auto;
        justify-content: center;
      }
    }
  `,
})
export class Toolbar {
  /** Nombre accesible del grupo de acciones. */
  readonly label = input('Acciones de la página');
}
