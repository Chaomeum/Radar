import { ChangeDetectionStrategy, Component } from '@angular/core';

/** Barra sobre la tabla: `ui-search-box` que crece y, a su lado, `ui-filter-drawer`. */
@Component({
  selector: 'ui-filter-bar',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `<ng-content />`,
  styles: `
    :host {
      display: flex;
      flex-wrap: wrap;
      align-items: center;
      gap: var(--space-3);
      margin-bottom: var(--space-4);
    }
    :host ::ng-deep ui-search-box {
      flex: 1 1 280px;
      max-width: 520px;
    }
    @media (max-width: 600px) {
      :host ::ng-deep ui-search-box {
        max-width: none;
      }
    }
  `,
})
export class FilterBar {}
