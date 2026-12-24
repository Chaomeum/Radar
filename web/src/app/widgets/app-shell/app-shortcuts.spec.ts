import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { AppShortcuts } from './app-shortcuts';

function press(key: string, target: EventTarget = document.body) {
  target.dispatchEvent(new KeyboardEvent('keydown', { key, bubbles: true, cancelable: true }));
}

function render() {
  TestBed.configureTestingModule({ providers: [provideRouter([])] });
  const fixture = TestBed.createComponent(AppShortcuts);
  const toggleRail = vi.fn();
  fixture.componentInstance.toggleRail.subscribe(toggleRail);
  const navigate = vi.spyOn(TestBed.inject(Router), 'navigateByUrl').mockResolvedValue(true);
  fixture.detectChanges();
  return { fixture, toggleRail, navigate };
}

const dialog = () => document.querySelector('[role="dialog"]');

describe('AppShortcuts', () => {
  it('«?» abre la lista de atajos y se cierra con su botón', async () => {
    const { fixture } = render();

    press('?');
    await vi.waitFor(() => {
      if (!dialog()) {
        throw new Error('El diálogo aún no cargó');
      }
    });

    expect(dialog()?.textContent).toContain('Atajos de teclado');
    expect(dialog()?.textContent).toContain('Ir a Nueva búsqueda');
    document.querySelector<HTMLButtonElement>('[aria-label="Cerrar"]')!.click();
    expect(dialog()).toBeNull();
    fixture.destroy();
  });

  it('«[» pide contraer la barra y «g» seguido de «b» va a Nueva búsqueda', () => {
    const { fixture, toggleRail, navigate } = render();

    press('[');
    press('g');
    press('b');

    expect(toggleRail).toHaveBeenCalledOnce();
    expect(navigate).toHaveBeenCalledWith('/buscar');
    fixture.destroy();
  });

  it('Ctrl K o ⌘ K piden el selector de contexto, también mientras se escribe', () => {
    const { fixture } = render();
    const context = vi.fn();
    fixture.componentInstance.context.subscribe(context);
    const input = document.body.appendChild(document.createElement('input'));
    const ctrl = new KeyboardEvent('keydown', {
      key: 'k',
      ctrlKey: true,
      bubbles: true,
      cancelable: true,
    });

    input.dispatchEvent(ctrl);
    document.body.dispatchEvent(
      new KeyboardEvent('keydown', { key: 'K', metaKey: true, bubbles: true }),
    );

    expect(context).toHaveBeenCalledTimes(2);
    expect(ctrl.defaultPrevented).toBe(true);
    input.remove();
    fixture.destroy();
  });

  it('no actúa mientras se escribe', () => {
    const { fixture, toggleRail, navigate } = render();
    const input = document.body.appendChild(document.createElement('input'));

    press('[', input);
    press('g', input);
    press('i', input);
    press('?', input);
    fixture.detectChanges();

    expect(toggleRail).not.toHaveBeenCalled();
    expect(navigate).not.toHaveBeenCalled();
    expect(dialog()).toBeNull();
    input.remove();
    fixture.destroy();
  });
});
