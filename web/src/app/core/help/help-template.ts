import { DestroyRef, Directive, TemplateRef, inject, input } from '@angular/core';
import { HelpService } from './help.service';

/**
 * Registers the page's contextual help for the «Ayuda» panel while the page is alive:
 * `<ng-template appHelp="¿Cómo leer estos resultados?">…</ng-template>`. The panel renders the template with
 * `ngTemplateOutlet`, so its bindings stay those of the page.
 */
@Directive({ selector: 'ng-template[appHelp]' })
export class HelpTemplate {
  /** Title shown in the panel under «En esta página». */
  readonly title = input.required<string>({ alias: 'appHelp' });

  constructor() {
    const help = inject(HelpService);
    const topic = { title: this.title, template: inject(TemplateRef) };
    help.register(topic);
    inject(DestroyRef).onDestroy(() => help.unregister(topic));
  }
}
