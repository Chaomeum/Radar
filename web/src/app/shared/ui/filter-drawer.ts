import { ChangeDetectionStrategy, Component, input, output, signal } from '@angular/core';
import { Dialog } from './dialog';
import { FilterBadge } from './filter-badge';
import { Icon } from './icon';

let nextId = 0;

/**
 * Botón «Filtros» (con globo de filtros activos) que abre un panel lateral con un `ui-filter-field` por criterio.
 * Los cambios se aplican al momento: el panel no tiene «Aplicar», solo «Limpiar filtros» (`cleared`).
 */
@Component({
  selector: 'ui-filter-drawer',
  imports: [Dialog, FilterBadge, Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <button
      type="button"
      class="btn filter-trigger"
      aria-haspopup="dialog"
      [attr.aria-expanded]="open()"
      (click)="open.set(true)"
    >
      <ui-icon name="filter" />
      Filtros
      <ui-filter-badge [count]="count()" />
      @if (count() > 0) {
        <span class="sr-only">({{ count() }} activos)</span>
      }
    </button>
    @if (open()) {
      <ui-dialog
        [drawer]="true"
        [labelledBy]="titleId"
        [describedBy]="hintId"
        width="min(440px, 100vw)"
        (closed)="open.set(false)"
      >
        <div class="drawer">
          <header>
            <h2 [id]="titleId">Filtros</h2>
            <p [id]="hintId">
              Muestra solo los elementos que coinciden con todos los criterios. Los cambios se
              aplican al momento.
            </p>
          </header>
          <div class="fields">
            <ng-content />
          </div>
          <footer>
            <button type="button" class="btn" [disabled]="count() === 0" (click)="cleared.emit()">
              Limpiar filtros
            </button>
          </footer>
        </div>
      </ui-dialog>
    }
  `,
  styles: `
    .filter-trigger {
      gap: var(--space-2);
    }
    .drawer {
      display: flex;
      flex-direction: column;
      min-height: 100%;
    }
    header {
      padding: var(--space-5) var(--space-5) var(--space-3);
      padding-right: 56px;
    }
    header p {
      margin: var(--space-1) 0 0;
      color: var(--muted);
    }
    .fields {
      display: grid;
      flex: 1;
      align-content: start;
      gap: var(--space-3);
      padding: var(--space-3) var(--space-5) var(--space-5);
    }
    footer {
      position: sticky;
      bottom: 0;
      padding: var(--space-4) var(--space-5);
      border-top: 1px solid var(--border);
      background: var(--surface);
    }
    footer .btn {
      width: 100%;
      justify-content: center;
    }
  `,
})
export class FilterDrawer {
  /** Número de filtros activos, para el globo y para habilitar «Limpiar filtros». */
  readonly count = input(0);
  readonly cleared = output<void>();

  protected readonly open = signal(false);
  private readonly uid = nextId++;
  protected readonly titleId = `filters-title-${this.uid}`;
  protected readonly hintId = `filters-hint-${this.uid}`;
}
