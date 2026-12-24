import { coverOf, sealPaths } from './seal';

describe('sello y tapa', () => {
  it('salen del código: el mismo código da el mismo dibujo y la misma tapa', () => {
    expect(sealPaths('aenza', 2)).toEqual(sealPaths('aenza', 2));
    expect(sealPaths('aenza', 2)).toHaveLength(2);
    expect(sealPaths('aenza', 1)[0]).not.toBe(sealPaths('copeinca', 1)[0]);
    expect(coverOf('ihub-ai')).toBe(coverOf('ihub-ai'));
  });

  it('la tapa elegida por el administrador gana; un color fuera de la paleta se ignora', () => {
    expect(coverOf('ihub-ai', 'plum')).toBe('plum');
    expect(coverOf('ihub-ai', '#ff0000')).toBe(coverOf('ihub-ai'));
    expect(coverOf('ihub-ai', null)).toBe(coverOf('ihub-ai'));
  });
});
