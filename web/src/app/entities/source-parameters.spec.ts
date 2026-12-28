import { sourceParameters } from './source-parameters';

describe('Datos que usa cada fuente', () => {
  it('distingue la búsqueda del Banco Mundial del documento que pide el portal', () => {
    const result = sourceParameters({ code: 'WBDEBARRED', country: 'INT' });
    expect(result.key).toBe('Nombre y tipo de sujeto');
    expect(result.guidance).toContain('no coteja el RUC');
  });

  it.each(['SUNAT', 'OSCEPROV', 'OSCECONTR', 'SEACEVIG', 'SEACEPROC'])(
    'explica el RUC de %s',
    (code) => {
      expect(sourceParameters({ code, country: 'PE' }).key).toContain('11 dígitos');
    },
  );

  it('diferencia documento de consulta y cotejo complementario', () => {
    expect(sourceParameters({ code: 'INDECOPI', country: 'PE' }).key).toBe('DNI o RUC');
    expect(sourceParameters({ code: 'SUNATCOACT', country: 'PE' }).guidance).toContain(
      'RUC opcional',
    );
    expect(sourceParameters({ code: 'OFAC', country: 'INT' }).guidance).toContain(
      'Documento opcional',
    );
    expect(sourceParameters({ code: 'GAFI', country: 'INT' }).key).toBe('País del sujeto');
  });

  it('respeta requisitos adicionales de la configuración y evita inventar los de fuentes nuevas', () => {
    const result = sourceParameters({
      code: 'OFAC',
      country: 'INT',
      requirements: [{ field: 'taxId', description: 'Subject document' }],
    });
    expect(result.key).toContain('Documento obligatorio');
    expect(result.guidance).not.toContain('opcional');
    expect(sourceParameters({ code: 'NUEVA', country: 'PE' }).key).toContain('confirmar');
  });
});
