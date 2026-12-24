import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { type GlyphName, Icon } from './icon';

export type IconName = GlyphName;

/** Botón (o enlace) de solo icono para acciones de tabla. El nombre accesible va en `aria-label`; `title` es la ayuda visual. */
@Component({
  selector: 'button[uiIconButton], a[uiIconButton]',
  imports: [Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'icon-btn' },
  template: `<ui-icon [name]="uiIconButton()" />`,
  styles: `
    :host {
      display: inline-grid;
      place-items: center;
      width: 32px;
      height: 32px;
      padding: 0;
      border: 1px solid transparent;
      border-radius: var(--radius-md);
      background: transparent;
      color: var(--muted);
      cursor: pointer;
    }
    :host(:hover:not(:disabled)) {
      background: var(--surface-2);
      border-color: var(--border);
      color: var(--text);
    }
    :host(.danger:hover:not(:disabled)) {
      color: var(--danger-ink);
    }
    :host(:disabled) {
      cursor: not-allowed;
      opacity: 0.55;
    }
  `,
})
export class IconButton {
  readonly uiIconButton = input.required<IconName>();
}
