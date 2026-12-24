import { highlight, searchContexts } from './context-search';

const projects = [
  {
    code: 'ihub-ai',
    name: 'iHub AI',
    tenants: [
      { code: 'aenza', name: 'Aenza' },
      { code: 'cp', name: 'Compañía Peruana' },
    ],
  },
  { code: 'spots', name: 'Spots', tenants: [] },
];

describe('búsqueda del selector de contexto', () => {
  it('encuentra clientes por nombre sin tildes o por código, y para EY también aplicaciones', () => {
    expect(searchContexts(projects, 'compania', true).map((h) => h.kind)).toEqual(['client']);
    expect(searchContexts(projects, 'CP', false)).toHaveLength(1);
    expect(searchContexts(projects, 'spo', true)).toEqual([{ kind: 'app', app: projects[1] }]);
    expect(searchContexts(projects, 'hub', false)).toEqual([]);
  });

  it('resalta el fragmento con el texto original, aunque la búsqueda no lleve tildes', () => {
    expect(highlight('Compañía Peruana', 'pania')).toEqual({
      pre: 'Com',
      hit: 'pañía',
      post: ' Peruana',
    });
    expect(highlight('Aenza', 'x')).toEqual({ pre: 'Aenza', hit: '', post: '' });
  });
});
