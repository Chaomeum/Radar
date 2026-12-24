import type { SubjectType } from './radar.models';

/** Tipo de documento de identidad o tributario: `code` viaja a la API (`documentType`), `label` es lo que ve la persona. */
export interface DocumentType {
  code: string;
  label: string;
  /** Tipos de persona a los que aplica. */
  types: readonly SubjectType[];
}

const COMPANY: readonly SubjectType[] = ['Company'];
const PERSON: readonly SubjectType[] = ['Person'];
const BOTH: readonly SubjectType[] = ['Company', 'Person'];

/** Cuando el país no tiene catálogo propio, o ninguno aplica al tipo de persona. */
export const OTHER_DOCUMENT_TYPE: DocumentType = { code: 'OTRO', label: 'Otro', types: BOTH };

/** Documentos por país (ISO alfa-2). Única fuente de la UI; «Otro» siempre se ofrece al final. */
export const DOCUMENT_TYPES_BY_COUNTRY: Readonly<Record<string, readonly DocumentType[]>> = {
  PE: [
    { code: 'RUC', label: 'RUC', types: BOTH },
    { code: 'DNI', label: 'DNI', types: PERSON },
    { code: 'CE', label: 'Carné de extranjería', types: PERSON },
    { code: 'PASAPORTE', label: 'Pasaporte', types: PERSON },
  ],
  CO: [
    { code: 'NIT', label: 'NIT', types: COMPANY },
    { code: 'CC', label: 'Cédula de ciudadanía', types: PERSON },
    { code: 'CE', label: 'Cédula de extranjería', types: PERSON },
  ],
  CL: [{ code: 'RUT', label: 'RUT', types: BOTH }],
  MX: [
    { code: 'RFC', label: 'RFC', types: BOTH },
    { code: 'CURP', label: 'CURP', types: PERSON },
  ],
  AR: [
    { code: 'CUIT', label: 'CUIT', types: BOTH },
    { code: 'CUIL', label: 'CUIL', types: PERSON },
    { code: 'DNI', label: 'DNI', types: PERSON },
  ],
  ES: [
    { code: 'NIF', label: 'NIF', types: PERSON },
    { code: 'CIF', label: 'CIF', types: COMPANY },
    { code: 'NIE', label: 'NIE', types: PERSON },
  ],
  BR: [
    { code: 'CNPJ', label: 'CNPJ', types: COMPANY },
    { code: 'CPF', label: 'CPF', types: PERSON },
  ],
  EC: [
    { code: 'RUC', label: 'RUC', types: BOTH },
    { code: 'CEDULA', label: 'Cédula', types: PERSON },
  ],
};

/** Documentos que se pueden elegir para un país y un tipo de persona; siempre incluye «Otro». */
export function documentTypesFor(country: string, type: SubjectType): DocumentType[] {
  const own = (DOCUMENT_TYPES_BY_COUNTRY[country] ?? []).filter((d) => d.types.includes(type));
  return [...own, OTHER_DOCUMENT_TYPE];
}

/** Nombre legible de un tipo de documento; si no está en el catálogo se muestra el código. */
export function documentTypeLabel(code: string | null | undefined): string {
  if (!code) {
    return '—';
  }
  for (const list of Object.values(DOCUMENT_TYPES_BY_COUNTRY)) {
    const found = list.find((d) => d.code === code);
    if (found) {
      return found.label;
    }
  }
  return code === OTHER_DOCUMENT_TYPE.code ? OTHER_DOCUMENT_TYPE.label : code;
}
