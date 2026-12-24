import { CdkTrapFocus } from '@angular/cdk/a11y';
import { ChangeDetectionStrategy, Component, computed, input, output } from '@angular/core';

/**
 * Diálogo modal (centrado) o panel lateral (`drawer`). Atrapa el foco, lo devuelve al cerrar y se cierra con Escape
 * o al pulsar fuera; el contenido decide cuándo se muestra con `@if`.
 */
@Component({
  selector: 'ui-dialog',
  imports: [CdkTrapFocus],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div
      class="backdrop"
      [class.drawer]="drawer()"
      [class.elevated]="elevated()"
      (click)="closed.emit()"
    >
      <div
        class="panel"
        [class.drawer]="drawer()"
        [attr.role]="dialogRole()"
        aria-modal="true"
        [attr.aria-label]="label() ?? (labelledBy() ? null : heading())"
        [attr.aria-labelledby]="labelledBy()"
        [attr.aria-describedby]="describedBy()"
        [style.--panel-width]="panelWidth()"
        cdkTrapFocus
        cdkTrapFocusAutoCapture
        (keydown.escape)="closed.emit()"
        (click)="$event.stopPropagation()"
      >
        @if (heading() && !drawer()) {
          <header class="head">
            <h2>{{ heading() }}</h2>
            <button type="button" class="head-close" aria-label="Cerrar" (click)="closed.emit()">
              ×
            </button>
          </header>
        }
        @if (drawer()) {
          <button type="button" class="drawer-close" aria-label="Cerrar" (click)="closed.emit()">
            ×
          </button>
        }
        <ng-content />
      </div>
    </div>
  `,
  styles: `
    .backdrop {
      position: fixed;
      inset: 0;
      z-index: 50;
      display: grid;
      place-items: center;
      padding: var(--space-4);
      background: var(--scrim);
    }
    .backdrop.elevated {
      z-index: 200;
      background: var(--scrim-strong);
    }
    .backdrop.drawer {
      z-index: 40;
      display: block;
      padding: 0;
      background: var(--scrim-soft);
    }
    .panel {
      width: var(--panel-width);
      display: grid;
      gap: var(--space-4);
      max-height: 90vh;
      overflow-y: auto;
      // Barra fina que solo aparece con el puntero encima, como en la navegación lateral.
      scrollbar-width: thin;
      scrollbar-color: transparent transparent;
      padding: var(--space-5);
      border-radius: var(--radius-xl);
      background: var(--surface);
      color: var(--text);
      box-shadow: var(--shadow-sm);
    }
    .panel:hover {
      scrollbar-color: var(--border) transparent;
    }
    .elevated .panel {
      box-shadow: var(--shadow-dialog);
    }
    .panel.drawer {
      position: fixed;
      top: 0;
      right: 0;
      bottom: 0;
      z-index: 41;
      display: block;
      gap: 0;
      max-height: none;
      padding: 0;
      overscroll-behavior: contain;
      border: 1px solid var(--border);
      border-radius: 0;
    }
    .head {
      display: flex;
      align-items: center;
      justify-content: space-between;
      gap: var(--space-3);
      padding-bottom: var(--space-3);
      border-bottom: 1px solid var(--border);
    }
    .head h2 {
      font-size: 1.125rem;
    }
    .head-close {
      flex: none;
      width: 32px;
      height: 32px;
      border: 0;
      border-radius: var(--radius-md);
      background: transparent;
      font-size: 1.375rem;
      line-height: 1;
      color: var(--muted);
      cursor: pointer;
    }
    .head-close:hover {
      background: var(--surface-2);
    }
    .drawer-close {
      position: absolute;
      top: 12px;
      right: 14px;
      z-index: 1;
      width: 32px;
      height: 32px;
      border: 0;
      border-radius: var(--radius-md);
      background: transparent;
      font-size: 1.375rem;
      line-height: 1;
      color: var(--muted);
      cursor: pointer;
    }
    .drawer-close:hover {
      background: var(--surface-2);
    }
    @media (max-width: 600px) {
      .panel.drawer {
        width: 100vw;
      }
    }
  `,
})
export class Dialog {
  readonly dialogRole = input<'dialog' | 'alertdialog'>('dialog');
  readonly drawer = input(false);
  /** Por encima de otros diálogos y paneles, p. ej. la confirmación de una acción destructiva. */
  readonly elevated = input(false);
  readonly label = input<string | null>(null);
  /** Título del diálogo: pinta la cabecera estándar (título y X) en los diálogos centrados. */
  readonly heading = input<string | null>(null);
  readonly labelledBy = input<string | null>(null);
  readonly describedBy = input<string | null>(null);
  readonly width = input<string | null>(null);
  readonly closed = output<void>();

  protected readonly panelWidth = computed(
    () => this.width() ?? (this.drawer() ? 'min(640px, 100vw)' : 'min(520px, 100%)'),
  );
}
