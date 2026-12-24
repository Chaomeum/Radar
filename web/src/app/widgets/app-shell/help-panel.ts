import { NgTemplateOutlet } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject, output } from '@angular/core';
import { PortalFlags } from '../../core/config/portal-flags';
import { HelpService } from '../../core/help/help.service';
import { Dialog } from '../../shared/ui/dialog';

/**
 * «Ayuda» side panel: the help the current page registered, the keyboard shortcuts and the external guide
 * (`helpUrl`) when configured. Ships in its own chunk; the shell creates it while `HelpService.opened()` is true.
 */
@Component({
  selector: 'app-help-panel',
  imports: [Dialog, NgTemplateOutlet],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <ui-dialog
      [drawer]="true"
      labelledBy="ayuda-titulo"
      width="min(560px, 100vw)"
      (closed)="help.hide()"
    >
      <div class="help">
        <header>
          <h2 id="ayuda-titulo">Ayuda</h2>
        </header>
        @if (help.topic(); as topic) {
          <section aria-labelledby="ayuda-pagina">
            <p class="eyebrow">En esta página</p>
            <h3 id="ayuda-pagina">{{ topic.title() }}</h3>
            <ng-container [ngTemplateOutlet]="topic.template" />
          </section>
        }
        <section aria-labelledby="ayuda-atajos">
          <h3 id="ayuda-atajos">Atajos de teclado</h3>
          <p class="muted">Muévete por el portal sin el ratón.</p>
          <button type="button" class="btn" aria-haspopup="dialog" (click)="shortcuts.emit()">
            Ver atajos de teclado <kbd>?</kbd>
          </button>
        </section>
        @if (flags.helpUrl(); as url) {
          <section aria-labelledby="ayuda-mas">
            <h3 id="ayuda-mas">Más ayuda</h3>
            <p class="muted">Guías y preguntas frecuentes de Radar.</p>
            <a class="btn" [href]="url" target="_blank" rel="noopener noreferrer">
              Abrir la guía de Radar
              <span class="sr-only">(se abre en otra pestaña)</span>
            </a>
          </section>
        }
      </div>
    </ui-dialog>
  `,
  styles: `
    header {
      position: sticky;
      top: 0;
      padding: var(--space-5) 56px var(--space-3) var(--space-5);
      border-bottom: 1px solid var(--border);
      background: var(--surface);
    }
    section {
      display: grid;
      grid-template-columns: minmax(0, 1fr);
      justify-items: start;
      gap: var(--space-2);
      padding: var(--space-5);
    }
    section + section {
      border-top: 1px solid var(--border);
    }
    section > * {
      margin: 0;
      max-width: 100%;
      min-width: 0;
    }
    section > :not(.btn) {
      justify-self: stretch;
    }
    .eyebrow {
      color: var(--muted);
      font-size: 0.75rem;
      font-weight: 600;
      letter-spacing: 0.04em;
      text-transform: uppercase;
    }
    h3 {
      font-size: 1rem;
    }
    .muted {
      color: var(--muted);
    }
  `,
})
export class HelpPanel {
  protected readonly help = inject(HelpService);
  protected readonly flags = inject(PortalFlags);

  /** The shell closes the panel and opens the shortcuts dialog. */
  readonly shortcuts = output<void>();
}
