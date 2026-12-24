import { ChangeDetectionStrategy, Component } from '@angular/core';
import { MOD } from './mod-key';

/** Atajos de teclado del portal; `AppShortcuts` los atiende. Una secuencia («G» y luego «I») va como varias teclas. */
export const SHORTCUTS: readonly { label: string; keys: readonly string[] }[] = [
  { label: 'Cambiar de aplicación o cliente', keys: [`${MOD} K`] },
  { label: 'Ir a Inicio', keys: ['G', 'I'] },
  { label: 'Ir a Nueva búsqueda', keys: ['G', 'B'] },
  { label: 'Contraer o expandir la barra lateral', keys: ['['] },
  { label: 'Ver los atajos', keys: ['?'] },
  { label: 'Cerrar un menú o diálogo', keys: ['Esc'] },
];

/** Lista de atajos (diálogo «?» y Configuración). */
@Component({
  selector: 'app-shortcut-list',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <dl>
      @for (s of shortcuts; track s.label) {
        <div class="row">
          <dt>{{ s.label }}</dt>
          <dd>
            @for (key of s.keys; track $index) {
              @if (!$first) {
                <span class="then">luego</span>
              }
              <kbd>{{ key }}</kbd>
            }
          </dd>
        </div>
      }
    </dl>
  `,
  styles: `
    dl {
      display: grid;
      margin: 0;
    }
    .row {
      display: flex;
      align-items: center;
      justify-content: space-between;
      gap: var(--space-4);
      padding: var(--space-2) 0;
      border-bottom: 1px solid var(--border);
    }
    .row:last-child {
      border-bottom: 0;
    }
    dd {
      display: inline-flex;
      align-items: center;
      gap: var(--space-1);
      margin: 0;
    }
    .then {
      color: var(--muted);
      font-size: 0.75rem;
    }
  `,
})
export class ShortcutList {
  protected readonly shortcuts = SHORTCUTS;
}
