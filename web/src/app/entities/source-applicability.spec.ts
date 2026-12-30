import type { SourceInfo, SubjectType } from './radar.models';
import { appliesTo, applicability } from './source-applicability';

// Catálogo de QA: código|país|tipos (P=natural, C=jurídica)|exige documento.
const CATALOGUE = `
ACN|US|PC|0 AM|INT|PC|0 BIS|INT|PC|0 CA|CA|PC|0 CGRANTIGUA|PE|P|0 CGRVIGENTE|PE|P|0 CMIC|US|PC|0
CONTADORES|CO|P|0 DEA|US|P|0 DIE|US|PC|0 EL|US|PC|0 FBI|US|P|0 FCPA|US|PC|0 FINRA|US|PC|0 FR|INT|PC|0
FTO|US|C|0 FTODELIST|US|C|0 GACETABO|BO|PC|0 GACETAPA|PA|PC|0 GAFI|INT|PC|0 GOBPE|PE|PC|0 IAREGALOS|INT|PC|0
IAVIAJES|INT|PC|0 ICIJ|INT|PC|0 IDB|INT|PC|0 INDECOPI|PE|PC|1 INDECOPIMULTA|PE|PC|1 INVIMA|CO|PC|0 ITAR|US|PC|0
MEU|US|PC|0 MINJUSLJ|PE|C|0 NSMBS|US|PC|0 OEFA|PE|PC|0 OFAC|INT|PC|0 ONU|INT|PC|0 ONUNC|INT|PC|0
OSCECONTR|PE|C|1 OSCEPROV|PE|C|1 PACO|CO|PC|0 PANAINHAB|PA|PC|0 PANAMULTA|PA|PC|0 PCAOB|US|PC|0 PLC|US|PC|0
SEACEPROC|PE|C|1 SEACEVIG|PE|C|1 SECENF|US|PC|0 SECOP|CO|PC|0 SECOPII|CO|PC|0 SIC|CO|PC|0 SIGEP|CO|P|0
SIMEVRL|CO|P|0 SIRI|CO|P|0 SMV|PE|C|0 SSI|US|PC|0 SUNAT|PE|C|1 SUNATCOACT|PE|PC|0 SUPERSOC|CO|C|0 TEL|US|C|0
UE|INT|PC|0 UETERR|INT|PC|0 UK|INT|PC|0 UVL|US|PC|0 VENDATA|VE|PC|0 WBDEBARRED|INT|PC|0
`;

const sources: SourceInfo[] = CATALOGUE.split(/\s+/)
  .filter(Boolean)
  .map((row) => {
    const [code, country, types, doc] = row.split('|');
    return {
      code,
      name: code,
      description: '',
      country,
      category: 'Sanctions',
      subjectTypes: [
        ...(types.includes('P') ? ['Person'] : []),
        ...(types.includes('C') ? ['Company'] : []),
      ] as SubjectType[],
      requirements: doc === '1' ? [{ field: 'taxId', description: '' }] : [],
      executionProfile: 'Http',
      cacheTtlHours: 24,
      timeoutSeconds: 60,
      updatedAt: '',
      selected: true,
    };
  });

function count(type: SubjectType, country: string, taxId = '20100070970') {
  return applicability(sources, { type, country, taxId }).applicable.length;
}

describe('applicability', () => {
  it('valida el RUC normalizado y evita ampliar una fuente documental', () => {
    const source = {
      ...sources.find((s) => s.code === 'SUNAT')!,
      taxIdChecksum: 'pe-ruc',
      allowsForeignName: true,
    };
    const subject = { type: 'Company' as const, country: 'PE', taxId: '201-0005-5237' };
    expect(applicability([source], subject).applicable).toHaveLength(1);
    expect(
      applicability([source], { ...subject, taxId: '20100055238' }).notApplicable[0].reason,
    ).toBe('invalidDocument');
    expect(
      applicability([source], { ...subject, country: 'CO' }, 'Exhaustive').notApplicable[0].reason,
    ).toBe('restricted');
  });

  it('reproduce el piloto de 19 códigos sin ampliar los conectores restringidos', () => {
    const pilot = new Set(
      'DEA FBI FCPA FINRA FTO PCAOB SECENF TEL SIC SIMEVRL GACETAPA PANAINHAB PANAMULTA MINJUSLJ OEFA SMV GACETABO CA VENDATA'.split(
        ' ',
      ),
    );
    const catalogue = sources.map((source) => ({
      ...source,
      allowsForeignName: pilot.has(source.code),
    }));
    for (const type of ['Person', 'Company'] as const) {
      const subject = {
        type,
        country: 'PE',
        taxId: type === 'Company' ? '20100070970' : '00000000',
      };
      const preview = applicability(catalogue, subject, 'Exhaustive');
      expect(preview.applicable).toHaveLength(type === 'Company' ? 40 : 36);
      expect(preview.applicable.length + preview.notApplicable.length).toBe(64);
      expect(preview.applicable.map((s) => s.code)).not.toContain('SECOP');
    }
  });

  it('uses the 64 sources of the QA catalogue', () => {
    expect(sources).toHaveLength(64);
  });

  it('matches the planner for a Peruvian company, a Peruvian person, a Colombian person and a US company', () => {
    expect(count('Company', 'PE')).toBe(27);
    expect(count('Person', 'PE')).toBe(22);
    expect(count('Person', 'CO')).toBe(24);
    expect(count('Company', 'US')).toBe(32);
  });

  it('explains each excluded source by type or country', () => {
    const { notApplicable } = applicability(sources, {
      type: 'Company',
      country: 'PE',
      taxId: '20100070970',
    });
    expect(notApplicable).toHaveLength(37);
    const reason = (code: string) => notApplicable.find((n) => n.source.code === code)?.reason;
    expect(reason('CGRVIGENTE')).toBe('subjectType');
    expect(reason('ACN')).toBe('country');
    expect(reason('FTO')).toBe('country');
  });

  it('leaves out the document sources until the document is typed', () => {
    const result = applicability(sources, { type: 'Company', country: 'PE', taxId: ' ' });
    expect(result.applicable).toHaveLength(20);
    expect(result.notApplicable.filter((n) => n.reason === 'document')).toHaveLength(7);
  });

  it('compares the country without case', () => {
    expect(
      applicability(sources, { type: 'Person', country: 'pe', taxId: '1' }).applicable,
    ).toHaveLength(22);
  });

  it('labels who a source applies to', () => {
    expect(appliesTo({ subjectTypes: ['Person', 'Company'] })).toBe('Ambas');
    expect(appliesTo({ subjectTypes: ['Person'] })).toBe('Persona natural');
    expect(appliesTo({ subjectTypes: ['Company'] })).toBe('Persona jurídica');
    expect(appliesTo({ subjectTypes: [] })).toBe('');
  });
});
