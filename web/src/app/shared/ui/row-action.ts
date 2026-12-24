import { Directive, booleanAttribute, input, output } from '@angular/core';
import type { IconName } from './icon-button';

/**
 * Una acción de una fila de tabla. No pinta nada: `ui-row-actions` la muestra como icono o como opción de su menú.
 * Con `link` navega (routerLink); si no, emite `run`.
 */
@Directive({ selector: 'ui-row-action' })
export class RowAction {
  readonly icon = input.required<IconName>();
  /** Texto corto del menú y ayuda visual del icono («Editar»). */
  readonly label = input.required<string>();
  /** Nombre accesible del icono con el objeto («Editar Acme»); por defecto, `label`. */
  readonly ariaLabel = input<string>();
  readonly link = input<string | readonly unknown[]>();
  readonly disabled = input(false, { transform: booleanAttribute });
  /** Ayuda visual cuando la acción está deshabilitada (por qué no se puede usar). */
  readonly hint = input<string>();
  readonly danger = input(false, { transform: booleanAttribute });
  readonly run = output<void>();
}
