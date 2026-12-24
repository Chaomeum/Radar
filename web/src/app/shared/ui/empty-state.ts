import { ChangeDetectionStrategy, Component, input } from '@angular/core';

/** Mensaje centrado cuando no hay datos o se están cargando; con `live` se anuncia a lectores de pantalla. */
@Component({
  selector: 'ui-empty-state',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `<p [attr.role]="live() ? 'status' : null"><ng-content /></p>`,
  styles: `
    p {
      margin: 0;
      padding: 32px;
      text-align: center;
      color: var(--muted);
    }
  `,
})
export class EmptyState {
  readonly live = input(false);
}
