import { Component, inject } from '@angular/core';
import { Dialog } from '../../shared/ui/dialog';
import { ConfirmService } from './confirm.service';

/** Accessible confirmation: focus is trapped, starts on the safe button, Escape cancels and focus returns to where it was. */
@Component({
  selector: 'app-confirm-dialog',
  imports: [Dialog],
  template: `
    @if (confirm.pending(); as request) {
      <ui-dialog
        dialogRole="alertdialog"
        [elevated]="true"
        width="min(28rem, 100%)"
        labelledBy="confirm-title"
        describedBy="confirm-message"
        (closed)="confirm.answer(false)"
      >
        <h2 id="confirm-title">{{ request.title }}</h2>
        <p id="confirm-message">{{ request.message }}</p>
        <div class="actions">
          <button type="button" class="btn" cdkFocusInitial (click)="confirm.answer(false)">
            {{ request.cancelLabel ?? 'Cancelar' }}
          </button>
          <button type="button" class="btn danger" (click)="confirm.answer(true)">
            {{ request.confirmLabel }}
          </button>
        </div>
      </ui-dialog>
    }
  `,
  styles: `
    h2 {
      margin: 0;
    }
    p {
      margin: 0 0 var(--space-3);
    }
    .actions {
      display: flex;
      justify-content: flex-end;
      gap: var(--space-2);
    }
    .danger {
      background: var(--danger);
      border-color: var(--danger);
      color: var(--on-danger);
    }
    .danger:hover:not(:disabled) {
      background: var(--danger);
      filter: brightness(0.9);
    }
  `,
})
export class ConfirmDialog {
  protected readonly confirm = inject(ConfirmService);
}
