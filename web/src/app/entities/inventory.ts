/** Catálogos del inventario de terceros: el código viaja a la API y la etiqueta es lo que ve la persona. */
export const THIRD_PARTY_TYPES: Readonly<Record<string, string>> = {
  Supplier: 'Proveedor',
  Customer: 'Cliente',
  Partner: 'Socio',
  Other: 'Otro',
};

export const SECTORS: Readonly<Record<string, string>> = {
  Agriculture: 'Agricultura y pesca',
  Mining: 'Minería e hidrocarburos',
  Energy: 'Energía y agua',
  Construction: 'Construcción',
  Manufacturing: 'Manufactura',
  Commerce: 'Comercio',
  Financial: 'Financiero y seguros',
  Technology: 'Tecnología',
  Telecommunications: 'Telecomunicaciones',
  Health: 'Salud',
  Education: 'Educación',
  Transport: 'Transporte y logística',
  RealEstate: 'Inmobiliario',
  Services: 'Servicios profesionales',
  Government: 'Sector público',
  Other: 'Otro',
};

/** Etiqueta de un código de catálogo; un código desconocido se muestra tal cual y uno vacío como raya. */
export function catalogLabel(
  catalog: Readonly<Record<string, string>>,
  code: string | null | undefined,
): string {
  return code ? (catalog[code] ?? code) : '—';
}
