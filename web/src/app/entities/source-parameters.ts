import type { SourceInfo } from './radar.models';
import { isInternational, needsDocument } from './source-applicability';

interface Profile {
  key: string;
  guidance: string;
  byDocument: boolean;
}
const profiles = new Map<string, Profile>();
function register(codes: string, key: string, guidance: string, byDocument = false) {
  for (const code of codes.split(' ')) profiles.set(code, { key, guidance, byDocument });
}

register(
  'SUNAT OSCEPROV OSCECONTR SEACEVIG SEACEPROC',
  'RUC válido de 11 dígitos',
  'Obligatorio. Radar valida el dígito de control. Contrasta la razón social con la ficha.',
  true,
);
register(
  'INDECOPI INDECOPIMULTA',
  'DNI o RUC',
  'Obligatorio. Usa el número correspondiente a la persona o empresa y verifica a quién pertenece.',
  true,
);
register(
  'GAFI',
  'País del sujeto',
  'Evalúa la jurisdicción. No identifica personas ni empresas. Sin país no se puede interpretar el resultado.',
);
register(
  'WBDEBARRED',
  'Nombre y tipo de sujeto',
  'El conector no coteja el RUC. Verifica el nombre completo, el país y el periodo de inhabilitación en la ficha oficial.',
);
register(
  'AM',
  'Nombre y país de edición',
  'El país orienta la selección de noticias. Verifica identidad, organización, fecha y rol en la nota. El documento no filtra la consulta de prensa.',
);
register(
  'GOBPE',
  'Nombre',
  'Verifica la entidad, la fecha y el rol del tercero en la publicación. El documento no filtra la consulta.',
);
register(
  'CGRANTIGUA CGRVIGENTE',
  'Nombre',
  'DNI opcional para cotejo exacto cuando figura en la lista.',
);
register(
  'SUNATCOACT',
  'Nombre o razón social',
  'RUC opcional para cotejo exacto cuando figura en la lista.',
);
register(
  'OFAC ONU ONUNC UE UETERR UK FR DIE ACN ITAR EL UVL MEU SSI CMIC PLC NSMBS',
  'Nombre o razón social',
  'Documento opcional para cotejo exacto si figura en la lista (mínimo 6 caracteres normalizados). Verifica alias e identidad.',
);
register(
  'SECOP SIRI INVIMA PACO SUPERSOC',
  'Nombre o razón social',
  'Documento opcional de al menos 5 dígitos para ampliar la consulta y contrastar identidad.',
);
register(
  'SECOPII SIGEP CONTADORES',
  'Nombre o razón social',
  'Documento opcional de al menos 5 dígitos para cotejar los resultados obtenidos por nombre.',
);
register(
  'IAREGALOS IAVIAJES',
  'Nombre o razón social',
  'CUIT o CUIL opcional cuando el registro lo incluye. Verifica el rol del tercero.',
);
register(
  'BIS ICIJ IDB OEFA CA FBI SIC SMV MINJUSLJ FTO FTODELIST TEL FINRA PCAOB DEA FCPA SECENF SIMEVRL PANAMULTA PANAINHAB GACETAPA GACETABO VENDATA',
  'Nombre o razón social',
  'Sin cotejo automático de documento. Contrasta el nombre completo y otros datos identificativos en el registro original.',
);
register(
  'INTERPOL',
  'Nombre',
  'Verifica la identidad en la ficha oficial. El conector Python busca por nombre.',
);
register(
  'PJ OTORONGO DIAN SIMEVJD SIMEVAC SIMEVCO SIMEVCA RPP CJRD SICOPCR',
  'Por confirmar',
  'Validar los requisitos del proveedor antes de habilitar esta fuente.',
);

type Input = Pick<SourceInfo, 'code' | 'country'> &
  Partial<Pick<SourceInfo, 'requirements' | 'subjectTypes'>>;

/** La configuración activa puede exigir más datos que el conector base. */
export function sourceParameters(source: Input) {
  const code = source.code.toUpperCase();
  const profile = profiles.get(code);
  const both = (source.subjectTypes?.length ?? 0) !== 1;
  const name = both
    ? 'Nombre o razón social'
    : source.subjectTypes?.includes('Person')
      ? 'Nombre completo'
      : 'Razón social';
  const fields = new Set<string>();

  const required = needsDocument({ requirements: source.requirements ?? [] });
  const ruc = source.requirements?.some(
    (r) => r.field === 'taxId' && /\bRUC\b/i.test(r.description),
  );
  const byDocument = profile?.byDocument;
  if (byDocument || required) {
    fields.add(
      ruc
        ? 'RUC válido de 11 dígitos'
        : byDocument && profile
          ? profile.key
          : 'Documento obligatorio',
    );
  }
  if (!profile && !required) fields.add('Parámetros por confirmar');
  if (!byDocument && profile)
    fields.add(profile.key === 'Nombre o razón social' ? name : profile.key);
  for (const r of source.requirements ?? []) {
    if (r.field === 'country' && isInternational(source)) fields.add('País del sujeto');
    if (!['country', 'taxId', 'name', 'type'].includes(r.field)) fields.add(r.field);
  }
  const guidance =
    profile?.guidance ?? 'Confirma los criterios de identificación con el administrador.';
  return {
    key: [...fields].join(' · ') || 'Parámetros por confirmar',
    guidance:
      required && !byDocument
        ? 'Radar exige el documento en esta configuración. ' + guidance.replace(' opcional', '')
        : guidance,
  };
}
