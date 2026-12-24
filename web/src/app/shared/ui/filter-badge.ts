import { ChangeDetectionStrategy, Component, input } from '@angular/core';

/** Globo con el número de filtros activos; no se muestra si es 0. */
@Component({
  selector: 'ui-filter-badge',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (count() > 0) {
      <span class="count">{{ count() }}</span>
    }
  `,
  styles: `
    :host {
      display: inline-flex;
    }
    .count {
      display: inline-grid;
      place-items: center;
      min-width: 20px;
      height: 20px;
      padding: 0 6px;
      border-radius: 999px;
      background: var(--primary);
      color: var(--on-primary);
      font-size: 0.75rem;
      font-weight: 700;
      line-height: 1;
    }
  `,
})
export class FilterBadge {
  readonly count = input(0);
}
