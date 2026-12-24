import type { ApplicationColor } from './radar.models';

export interface EntraConfig {
  clientId: string;
  tenantId: string;
  /** Scope de la API de Radar, por ejemplo api://{clientId}/access_as_user. Vacío: la API recibe el ID token. */
  apiScope: string;
}

export interface Me {
  email: string | null;
  displayName: string | null;
  role: 'Admin' | 'Operator' | 'Client' | null;
  roles: string[];
  /** Códigos de los clientes a los que está vinculado (solo rol Client). */
  tenants?: string[];
}

export interface PortalProject {
  code: string;
  name: string;
  /** Clave de la paleta curada; `null` o ausente: el portal deriva el color. */
  color?: ApplicationColor | null;
  /** `logoVersion`: versión del logo del cliente (su ETag); `null` o ausente si no tiene. */
  tenants: { code: string; name: string; logoVersion?: string | null }[];
}

export interface PortalUser {
  id: string;
  email: string;
  displayName: string;
  role: 'Admin' | 'Operator' | 'Client';
  tenants?: string[];
  isActive: boolean;
  createdAt: string;
  lastLoginAt: string | null;
}
