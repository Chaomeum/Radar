import { ChangeDetectionStrategy, Component, input, output } from '@angular/core';

export const PAGE_SIZES: readonly number[] = [10, 20, 50, 100];

/** Pie de tabla: rango mostrado, filas por página y navegación entre páginas. La página es de base 0. */
@Component({
  selector: 'ui-pager',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="pager">
      <span>{{ label() }}</span>
      <div class="pager-controls">
        <label>
          Filas por página
          <select [value]="size()" (change)="sizeChange.emit(+$any($event.target).value)">
            @for (n of sizes(); track n) {
              <option [value]="n">{{ n }}</option>
            }
          </select>
        </label>
        <button
          type="button"
          class="btn icon"
          aria-label="Página anterior"
          [disabled]="page() <= 0"
          (click)="step.emit(-1)"
        >
          ‹
        </button>
        <strong>{{ page() + 1 }} / {{ pages() || 1 }}</strong>
        <button
          type="button"
          class="btn icon"
          aria-label="Página siguiente"
          [disabled]="page() >= pages() - 1"
          (click)="step.emit(1)"
        >
          ›
        </button>
      </div>
    </div>
  `,
  styles: `
    .pager {
      display: flex;
      flex-wrap: wrap;
      align-items: center;
      justify-content: space-between;
      gap: var(--space-3);
      padding: 14px 20px;
      color: var(--muted);
    }
    .pager-controls {
      display: flex;
      align-items: center;
      gap: var(--space-3);
    }
    .pager-controls strong {
      min-width: 48px;
      text-align: center;
      color: var(--text);
    }
    .btn.icon {
      padding: 4px 12px;
      font-size: 1.125rem;
      line-height: 1.2;
    }
  `,
})
export class Pager {
  readonly label = input.required<string>();
  readonly page = input.required<number>();
  readonly pages = input.required<number>();
  readonly size = input.required<number>();
  readonly sizes = input<readonly number[]>(PAGE_SIZES);
  readonly sizeChange = output<number>();
  /** -1 página anterior, 1 página siguiente. */
  readonly step = output<-1 | 1>();
}
