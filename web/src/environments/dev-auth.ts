/** Personas de desarrollo que la API reconoce por el header X-Radar-User (datos de ejemplo del seed). */
export const DEV_PERSONAS = [
  { email: 'dev.admin@radar.local', label: 'Administrador EY' },
  { email: 'dev.client@radar.local', label: 'Cliente demo A' },
] as const;

export interface DevAuth {
  application: string;
  tenants: { code: string; name: string }[];
}
