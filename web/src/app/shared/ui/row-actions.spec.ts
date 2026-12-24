import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { expectNoA11yViolations } from '../../../testing/a11y';
import { RowAction } from './row-action';
import { RowActions } from './row-actions';

@Component({
  imports: [RowAction, RowActions],
  template: `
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
            <th scope="row">Acme</th>
            <td class="actions">
              <ui-row-actions label="Acciones de Acme">
                <ui-row-action
                  icon="view"
                  label="Ver detalle"
                  ariaLabel="Ver detalle de Acme"
                  [link]="['/terceros', 'a1']"
                />
                <ui-row-action
                  icon="edit"
                  label="Editar"
                  ariaLabel="Editar Acme"
                  (run)="edited.set(edited() + 1)"
                />
                @if (archivable()) {
                  <ui-row-action
                    icon="delete"
                    label="Archivar"
                    danger
                    disabled
                    hint="No se puede archivar"
                  />
                }
              </ui-row-actions>
            </td>
          </tr>
          <tr>
            <th scope="row">Beta</th>
            <td class="actions">
              <ui-row-actions label="Acciones de Beta">
                <ui-row-action icon="edit" label="Editar" ariaLabel="Editar Beta" />
              </ui-row-actions>
            </td>
          </tr>
        </tbody>
      </table>
    </div>
  `,
})
class Host {
  readonly edited = signal(0);
  readonly archivable = signal(true);
}

describe('RowActions', () => {
  const render = () => {
    TestBed.configureTestingModule({ providers: [provideRouter([])] });
    const fixture = TestBed.createComponent(Host);
    document.body.appendChild(fixture.nativeElement);
    fixture.detectChanges();
    return { fixture, root: fixture.nativeElement as HTMLElement };
  };
  // jsdom no evalúa container queries: se simula la tabla estrecha para que el «⋮» sea visible y enfocable.
  const narrow = document.createElement('style');
  narrow.textContent = 'ui-row-actions .more { display: inline-grid !important; }';
  beforeAll(() => document.head.appendChild(narrow));
  afterAll(() => narrow.remove());
  const menuItems = () => [
    ...document.querySelectorAll<HTMLElement>('[role=menu] [role=menuitem]'),
  ];

  afterEach(() =>
    document.querySelectorAll('.cdk-overlay-container').forEach((c) => (c.innerHTML = '')),
  );

  it('muestra cada acción como icono con nombre accesible y enlace', () => {
    const { root } = render();
    const view = root.querySelector<HTMLAnchorElement>('a[aria-label="Ver detalle de Acme"]')!;
    expect(view.getAttribute('href')).toBe('/terceros/a1');
    expect(view.title).toBe('Ver detalle');
    const archive = root.querySelector<HTMLButtonElement>('button[aria-label="Archivar"]')!;
    expect(archive.disabled).toBe(true);
    expect(archive.title).toBe('No se puede archivar');
  });

  it('agrupa en «⋮» solo las filas con más de una acción', () => {
    const { root } = render();
    expect(root.querySelector('button[aria-label="Acciones de Acme"]')).not.toBeNull();
    expect(root.querySelector('button[aria-label="Acciones de Beta"]')).toBeNull();
  });

  it('abre un menú con las etiquetas y ejecuta la acción elegida', () => {
    const { fixture, root } = render();
    const trigger = root.querySelector<HTMLButtonElement>('button[aria-label="Acciones de Acme"]')!;
    expect(trigger.getAttribute('aria-haspopup')).toBe('menu');
    trigger.click();
    fixture.detectChanges();
    expect(trigger.getAttribute('aria-expanded')).toBe('true');
    const menu = document.getElementById(trigger.getAttribute('aria-controls')!)!;
    expect(menu.getAttribute('role')).toBe('menu');
    expect(menuItems().map((i) => i.textContent!.trim())).toEqual([
      'Ver detalle',
      'Editar',
      'Archivar',
    ]);
    expect(document.activeElement).toBe(menuItems()[0]);
    expect(menuItems()[0].getAttribute('href')).toBe('/terceros/a1');
    expect(menuItems()[2].getAttribute('aria-disabled')).toBe('true');

    menuItems()[2].click();
    fixture.detectChanges();
    expect(menuItems()).toHaveLength(3);

    menuItems()[1].click();
    fixture.detectChanges();
    expect(fixture.componentInstance.edited()).toBe(1);
    expect(menuItems()).toHaveLength(0);
    expect(trigger.getAttribute('aria-expanded')).toBe('false');
    expect(document.activeElement).toBe(trigger);
  });

  it('se maneja con el teclado y devuelve el foco al botón', () => {
    const { fixture, root } = render();
    const trigger = root.querySelector<HTMLButtonElement>('button[aria-label="Acciones de Acme"]')!;
    const key = (target: EventTarget, k: string) => {
      target.dispatchEvent(
        new KeyboardEvent('keydown', { key: k, bubbles: true, cancelable: true }),
      );
      fixture.detectChanges();
    };
    key(trigger, 'ArrowUp');
    expect(document.activeElement).toBe(menuItems()[2]);
    key(document.activeElement!, 'ArrowDown');
    expect(document.activeElement).toBe(menuItems()[0]);
    key(document.activeElement!, 'End');
    expect(document.activeElement).toBe(menuItems()[2]);
    key(document.activeElement!, 'Home');
    expect(document.activeElement).toBe(menuItems()[0]);
    key(document.activeElement!, 'Escape');
    expect(menuItems()).toHaveLength(0);
    expect(document.activeElement).toBe(trigger);
  });

  it('sigue los cambios de las acciones proyectadas', () => {
    const { fixture, root } = render();
    fixture.componentInstance.archivable.set(false);
    fixture.detectChanges();
    expect(root.querySelector('button[aria-label="Archivar"]')).toBeNull();
    expect(root.querySelector('button[aria-label="Acciones de Acme"]')).not.toBeNull();
  });

  it('no tiene violaciones de accesibilidad', async () => {
    const { fixture } = render();
    await expectNoA11yViolations(fixture);
  });
});
