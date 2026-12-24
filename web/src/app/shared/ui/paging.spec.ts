import { PagingState } from './paging';

const items = Array.from({ length: 25 }, (_, i) => i + 1);

describe('PagingState', () => {
  it('recorta a la primera página con el rango en español', () => {
    const view = new PagingState().view('t', items, 'filas');

    expect(view.rows).toEqual(items.slice(0, 10));
    expect(view.pages).toBe(3);
    expect(view.label).toBe('Mostrando 1 a 10 de 25 filas');
  });

  it('avanza, retrocede y cambia el tamaño volviendo a la primera página', () => {
    const paging = new PagingState();
    paging.step('t', 1, paging.view('t', items, 'filas'));
    paging.step('t', 1, paging.view('t', items, 'filas'));
    expect(paging.view('t', items, 'filas').rows).toEqual([21, 22, 23, 24, 25]);

    paging.step('t', -1, paging.view('t', items, 'filas'));
    expect(paging.view('t', items, 'filas').page).toBe(1);

    paging.setSize('t', 20);
    const view = paging.view('t', items, 'filas');
    expect(view.page).toBe(0);
    expect(view.rows.length).toBe(20);
  });

  it('ajusta la página si la lista se encoge y lleva cada tabla por separado', () => {
    const paging = new PagingState();
    paging.step('a', 1, paging.view('a', items, 'filas'));
    paging.step('a', 1, paging.view('a', items, 'filas'));

    expect(paging.view('a', items.slice(0, 12), 'filas').page).toBe(1);
    expect(paging.view('b', items, 'filas').page).toBe(0);
    expect(paging.view('a', [], 'filas').label).toBe('Sin resultados');
  });

  it('reset vuelve a la primera página', () => {
    const paging = new PagingState();
    paging.step('t', 1, paging.view('t', items, 'filas'));
    paging.reset('t');

    expect(paging.view('t', items, 'filas').page).toBe(0);
  });
});
