import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { expectNoA11yViolations } from '../../../testing/a11y';
import { FilterBar } from './filter-bar';
import { FilterDrawer } from './filter-drawer';
import { FilterField } from './filter-field';
import { Icon } from './icon';
import { activeFilters, LatestRequest } from './live-request';
import { SearchBox } from './search-box';
import { Toolbar } from './toolbar';

@Component({
  imports: [FilterBar, FilterDrawer, FilterField, Icon, SearchBox, Toolbar],
  template: `
    <ui-toolbar>
      <button type="button" class="btn primary"><ui-icon name="add" /> Crear</button>
    </ui-toolbar>
    <ui-filter-bar>
      <ui-search-box label="Buscar" placeholder="Buscar..." [(value)]="query" />
      <ui-filter-drawer [count]="count()" (cleared)="clear()">
        <ui-filter-field label="Estado" controlId="f-state">
          <select id="f-state" [value]="state()" (change)="state.set($any($event.target).value)">
            <option value="">Todos</option>
            <option value="ok">Correcto</option>
          </select>
        </ui-filter-field>
      </ui-filter-drawer>
    </ui-filter-bar>
  `,
})
class Host {
  readonly query = signal('');
  readonly state = signal('');
  readonly count = () => activeFilters([this.state()]);
  clear(): void {
    this.state.set('');
  }
}

describe('kit de filtros', () => {
  beforeEach(() => vi.useFakeTimers());
  afterEach(() => vi.useRealTimers());

  const setup = () => {
    const fixture = TestBed.createComponent(Host);
    fixture.detectChanges();
    return fixture;
  };
  const type = (fixture: ReturnType<typeof setup>, value: string) => {
    const input = (fixture.nativeElement as HTMLElement).querySelector('input[type=search]')!;
    (input as HTMLInputElement).value = value;
    input.dispatchEvent(new Event('input'));
  };
  const trigger = (fixture: ReturnType<typeof setup>) =>
    (fixture.nativeElement as HTMLElement).querySelector<HTMLButtonElement>('.filter-trigger')!;

  it('la búsqueda aplica tras 300 ms de pausa y Enter la aplica al instante', () => {
    const fixture = setup();
    type(fixture, 'ana');
    vi.advanceTimersByTime(299);
    expect(fixture.componentInstance.query()).toBe('');
    vi.advanceTimersByTime(1);
    expect(fixture.componentInstance.query()).toBe('ana');

    type(fixture, 'ana lopez');
    const input = (fixture.nativeElement as HTMLElement).querySelector('input[type=search]')!;
    input.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter' }));
    expect(fixture.componentInstance.query()).toBe('ana lopez');
  });

  it('un valor externo vacío limpia el cuadro', () => {
    const fixture = setup();
    type(fixture, 'ana');
    vi.advanceTimersByTime(300);
    fixture.detectChanges();
    fixture.componentInstance.query.set('');
    fixture.detectChanges();
    fixture.detectChanges();
    const input = (fixture.nativeElement as HTMLElement).querySelector<HTMLInputElement>(
      'input[type=search]',
    )!;
    expect(input.value).toBe('');
  });

  it('el globo cuenta los filtros activos y «Limpiar filtros» los borra', () => {
    const fixture = setup();
    const host = fixture.componentInstance;
    expect(trigger(fixture).textContent).not.toMatch(/\d/);
    host.state.set('ok');
    fixture.detectChanges();
    expect(trigger(fixture).textContent).toContain('1');

    trigger(fixture).click();
    fixture.detectChanges();
    const clear = [...document.querySelectorAll<HTMLButtonElement>('button')].find((b) =>
      b.textContent!.includes('Limpiar filtros'),
    )!;
    expect(clear.disabled).toBe(false);
    clear.click();
    fixture.detectChanges();
    expect(host.state()).toBe('');
    expect(clear.disabled).toBe(true);
  });

  it('el panel se abre, muestra su subtítulo y Escape lo cierra', () => {
    const fixture = setup();
    trigger(fixture).click();
    fixture.detectChanges();
    expect(trigger(fixture).getAttribute('aria-expanded')).toBe('true');
    expect(document.body.textContent).toContain('Los cambios se aplican al momento');
    expect(document.querySelector('#f-state')).not.toBeNull();

    document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
    document.querySelector('dialog, [role=dialog]')?.dispatchEvent(
      new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }),
    );
    fixture.detectChanges();
    expect(document.querySelector('#f-state')).toBeNull();
  });

  it('no tiene violaciones de accesibilidad, con el panel cerrado y abierto', async () => {
    vi.useRealTimers();
    const fixture = setup();
    await expectNoA11yViolations(fixture);
    trigger(fixture).click();
    fixture.detectChanges();
    await expectNoA11yViolations(fixture);
  });
});

describe('LatestRequest', () => {
  it('descarta la respuesta de una consulta reemplazada y cancela su señal', async () => {
    const latest = new LatestRequest();
    let signalOfFirst!: AbortSignal;
    let finishFirst!: (v: string) => void;
    const first = latest.run(
      (signal) =>
        new Promise<string>((resolve) => {
          signalOfFirst = signal;
          finishFirst = resolve;
        }),
    );
    const second = latest.run(async () => 'nuevo');
    expect(signalOfFirst.aborted).toBe(true);
    finishFirst('viejo');
    expect(await first).toBeUndefined();
    expect(await second).toBe('nuevo');
    expect(latest.pending).toBe(false);
  });

  it('propaga errores de la consulta vigente', async () => {
    await expect(new LatestRequest().run(() => Promise.reject(new Error('x')))).rejects.toThrow('x');
  });
});

describe('activeFilters', () => {
  it('ignora vacíos y false', () => {
    expect(activeFilters(['', '  ', 'a', false, true, null, undefined])).toBe(2);
  });
});
