import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { expectNoA11yViolations } from '../../../testing/a11y';
import { PortalFlags } from '../../core/config/portal-flags';
import { HelpTemplate } from '../../core/help/help-template';
import { HelpService } from '../../core/help/help.service';
import { HelpPanel } from './help-panel';

/** A page that contributes its help while `present` is true, next to the open panel. */
@Component({
  imports: [HelpPanel, HelpTemplate],
  template: `
    @if (present()) {
      <ng-template appHelp="Cómo leer la página">Hay {{ count() }} resultados.</ng-template>
    }
    <app-help-panel (shortcuts)="shortcuts = shortcuts + 1" />
  `,
})
class PageWithHelp {
  readonly present = signal(true);
  readonly count = signal(1);
  shortcuts = 0;
}

function render(helpUrl: string | null = null) {
  TestBed.inject(PortalFlags).helpUrl.set(helpUrl);
  const help = TestBed.inject(HelpService);
  help.show();
  const fixture = TestBed.createComponent(PageWithHelp);
  fixture.detectChanges();
  const el = fixture.nativeElement as HTMLElement;
  return { fixture, el, help, panel: el.querySelector<HTMLElement>('[role="dialog"]')! };
}

describe('HelpPanel', () => {
  it('muestra la ayuda de la página con sus datos en vivo y la quita cuando la página se va', () => {
    const { fixture, el, help, panel } = render();

    expect(panel.getAttribute('aria-modal')).toBe('true');
    expect(panel.querySelector('#ayuda-titulo')!.textContent).toBe('Ayuda');
    const section = panel.querySelector('section[aria-labelledby="ayuda-pagina"]')!;
    expect(section.textContent).toContain('En esta página');
    expect(section.querySelector('h3')!.textContent).toBe('Cómo leer la página');
    expect(section.textContent).toContain('Hay 1 resultados.');

    fixture.componentInstance.count.set(3);
    fixture.detectChanges();
    expect(el.textContent).toContain('Hay 3 resultados.');

    fixture.componentInstance.present.set(false);
    fixture.detectChanges();
    expect(help.topic()).toBeNull();
    expect(el.textContent).not.toContain('En esta página');
    expect(el.textContent).toContain('Atajos de teclado');
  });

  it('enlaza la guía externa solo si helpUrl está configurado', () => {
    const without = render();
    expect(without.el.querySelector('a[target="_blank"]')).toBeNull();
    expect(without.el.textContent).not.toContain('Más ayuda');
    without.fixture.destroy();

    const configured = render('https://ayuda.example/radar');
    const link = configured.el.querySelector<HTMLAnchorElement>('a[target="_blank"]')!;
    expect(configured.el.textContent).toContain('Más ayuda');
    expect(link.getAttribute('href')).toBe('https://ayuda.example/radar');
    expect(link.rel).toContain('noopener');
    expect(link.textContent).toContain('(se abre en otra pestaña)');
  });

  it('pide los atajos y se cierra con Escape', () => {
    const { fixture, help, panel } = render();

    [...panel.querySelectorAll('button')]
      .find((b) => b.textContent?.includes('Ver atajos de teclado'))!
      .click();
    expect(fixture.componentInstance.shortcuts).toBe(1);

    panel.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
    expect(help.opened()).toBe(false);
  });

  it('no tiene problemas de accesibilidad detectables', async () => {
    const { fixture } = render('https://ayuda.example/radar');
    await expectNoA11yViolations(fixture);
  });
});
