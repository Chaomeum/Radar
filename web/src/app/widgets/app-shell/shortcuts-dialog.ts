import { ChangeDetectionStrategy, Component, output } from '@angular/core';
import { ShortcutList } from '../../core/ui/shortcut-list';
import { Dialog } from '../../shared/ui/dialog';

/** Diálogo «?» con la lista de atajos. Llega en su propio fragmento: `AppShortcuts` lo pide al abrirlo. */
@Component({
  selector: 'app-shortcuts-dialog',
  imports: [Dialog, ShortcutList],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <ui-dialog heading="Atajos de teclado" width="min(440px, 100%)" (closed)="closed.emit()">
      <p class="hint">Funcionan en todo el portal, salvo mientras escribes.</p>
      <app-shortcut-list />
    </ui-dialog>
  `,
  styles: `
    .hint {
      margin: 0;
      color: var(--muted);
    }
  `,
})
export class ShortcutsDialog {
  readonly closed = output<void>();
}
