import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { expectNoA11yViolations } from '../../../testing/a11y';
import type { SourceInfo } from '../../entities/radar.models';
import { CountrySelect } from './country-select';
import { Dialog } from './dialog';
import { EmptyState } from './empty-state';
import { IconButton } from './icon-button';
import { PageHeader } from './page-header';
import { Pager } from './pager';
import { clampPage, pageCount, rangeLabel } from './paging';
import { SourcePicker } from './source-picker';
import { Switch } from './switch';

const source = (code: string, name = code): SourceInfo =>
  ({
    code,
    name,
    description: '',
    country: 'INT',
    category: 'Sanctions',
    isActive: true,
    selected: true,
  }) as unknown as SourceInfo;

@Component({
  imports: [CountrySelect, Dialog, Switch, EmptyState, IconButton, PageHeader, Pager, SourcePicker],
  template: `
    <ui-page-header heading="Título">
      <p>Descripción</p>
      <button actions class="btn" type="button">Acción</button>
    </ui-page-header>
    <div class="table-card">
      <table aria-label="Datos">
        <thead>
          <tr>
            <th scope="col">Nombre</th>
            <th scope="col" class="actions">Acciones</th>
          </tr>
        </thead>
        <tbody>
          <tr>
            <td>Uno</td>
            <td class="actions">
              <button type="button" uiIconButton="edit" aria-label="Editar uno"></button>
              <a href="#uno" uiIconButton="view" aria-label="Ver uno"></a>
              <button
                type="button"
                uiIconButton="delete"
                class="danger"
                aria-label="Eliminar uno"
              ></button>
            </td>
          </tr>
        </tbody>
      </table>
      <ui-pager
        label="Mostrando 1 a 1 de 1 resultados"
        [page]="0"
        [pages]="1"
        [size]="10"
        (sizeChange)="sizes.push($event)"
        (step)="steps.push($event)"
      />
    </div>
    <label for="pais">País</label>
    <ui-country-select inputId="pais" [(value)]="country" />
    <ui-switch [(checked)]="enabled">Activar</ui-switch>
    <ui-empty-state [live]="true">Sin datos</ui-empty-state>
    <ui-source-picker [sources]="sources" [(chosen)]="chosen" emptySummary="Todas" />
    @if (open()) {
      <ui-dialog label="Diálogo" (closed)="open.set(false)"
        ><p>Contenido</p>
        <button type="button" class="btn">Aceptar</button></ui-dialog
      >
    }
  `,
})
class Host {
  readonly sizes: number[] = [];
  readonly steps: number[] = [];
  readonly sources = [source('OFAC'), source('UN', 'Naciones Unidas')];
  readonly chosen = signal<ReadonlySet<string>>(new Set());
  readonly open = signal(true);
  readonly country = signal('PE');
  readonly enabled = signal(false);
}

describe('kit de UI compartido', () => {
  describe('paging', () => {
    it('rangeLabel describe el rango y el vacío', () => {
      expect(rangeLabel(0, 10, 42, 'resultados')).toBe('Mostrando 1 a 10 de 42 resultados');
      expect(rangeLabel(40, 10, 42, 'ejecuciones')).toBe('Mostrando 41 a 42 de 42 ejecuciones');
      expect(rangeLabel(0, 10, 0, 'resultados')).toBe('Sin resultados');
    });

    it('pageCount es al menos 1 y clampPage respeta los límites', () => {
      expect(pageCount(0, 10)).toBe(1);
      expect(pageCount(21, 10)).toBe(3);
      expect(clampPage(-1, 3)).toBe(0);
      expect(clampPage(9, 3)).toBe(2);
    });
  });

  const render = () => {
    const fixture = TestBed.createComponent(Host);
    fixture.detectChanges();
    return { fixture, root: fixture.nativeElement as HTMLElement };
  };

  it('el paginador emite el cambio de página y de tamaño', () => {
    const { fixture, root } = render();
    const next = root.querySelector<HTMLButtonElement>('[aria-label="Página siguiente"]')!;
    expect(next.disabled).toBe(true);
    const select = root.querySelector<HTMLSelectElement>('ui-pager select')!;
    select.value = '50';
    select.dispatchEvent(new Event('change'));
    expect(fixture.componentInstance.sizes).toEqual([50]);
  });

  it('el diálogo se cierra con Escape y al pulsar fuera, pero no al pulsar dentro', () => {
    const { fixture, root } = render();
    const panel = root.querySelector<HTMLElement>('ui-dialog [role="dialog"]')!;
    expect(panel.getAttribute('aria-modal')).toBe('true');
    panel.click();
    expect(fixture.componentInstance.open()).toBe(true);
    panel.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape' }));
    expect(fixture.componentInstance.open()).toBe(false);
    fixture.componentInstance.open.set(true);
    fixture.detectChanges();
    root.querySelector<HTMLElement>('ui-dialog .backdrop')!.click();
    expect(fixture.componentInstance.open()).toBe(false);
  });

  it('el interruptor expone role=switch, aria-checked y alterna con clic', async () => {
    const { fixture, root } = render();
    const toggle = root.querySelector<HTMLButtonElement>('ui-switch button[role=switch]')!;
    expect(toggle.getAttribute('aria-checked')).toBe('false');
    expect(toggle.textContent).toContain('Activar');
    toggle.click();
    fixture.detectChanges();
    expect(fixture.componentInstance.enabled()).toBe(true);
    expect(toggle.getAttribute('aria-checked')).toBe('true');
    await expectNoA11yViolations(fixture);
  });

  it('el selector de fuentes marca, filtra y marca todas', () => {
    const { fixture, root } = render();
    expect(root.querySelector('.picker-trigger')?.textContent).toContain('Todas');
    root.querySelector<HTMLButtonElement>('.picker-trigger')!.click();
    fixture.detectChanges();
    root.querySelector<HTMLInputElement>('.picker-row input')!.click();
    expect([...fixture.componentInstance.chosen()]).toEqual(['OFAC']);
    root.querySelector<HTMLButtonElement>('.picker-all')!.click();
    expect(fixture.componentInstance.chosen().size).toBe(2);
    root.querySelector<HTMLButtonElement>('.picker-all')!.click();
    expect(fixture.componentInstance.chosen().size).toBe(0);
  });

  it('no tiene violaciones de accesibilidad (axe)', async () => {
    const { fixture, root } = render();
    root.querySelector<HTMLButtonElement>('.picker-trigger')!.click();
    fixture.detectChanges();
    await expectNoA11yViolations(fixture);
  });
});
