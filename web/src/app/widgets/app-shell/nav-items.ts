/** Enlace de la navegación principal; `icon` es el trazo SVG (viewBox 24×24). */
export interface NavItem {
  readonly path: string;
  readonly label: string;
  readonly icon: string;
}

/** Sección de la navegación; sin título se pinta sin encabezado. */
export interface NavGroup {
  readonly title: string | null;
  readonly items: readonly NavItem[];
}

const HOME = 'm3 11 9-8 9 8M5 10v10h14V10';

/** Antes de elegir aplicación y cliente solo hay una entrada. */
export const PICK_NAV: readonly NavGroup[] = [
  { title: null, items: [{ path: '/inicio', label: 'Elegir aplicación y cliente', icon: HOME }] },
];

export const CLIENT_NAV: readonly NavGroup[] = [
  { title: null, items: [{ path: '/inicio', label: 'Inicio', icon: HOME }] },
  {
    title: 'Cartera',
    items: [
      {
        path: '/terceros',
        label: 'Terceros',
        icon: 'M3 7l9-4 9 4-9 4-9-4Zm0 5 9 4 9-4M3 17l9 4 9-4',
      },
    ],
  },
  {
    title: 'Revisiones',
    items: [
      {
        path: '/buscar',
        label: 'Nueva búsqueda',
        icon: 'M11 4a7 7 0 1 0 0 14 7 7 0 0 0 0-14Zm9 16-4-4',
      },
      {
        path: '/busquedas',
        label: 'Resultados',
        icon: 'M12 7v5l3 2m6-2a9 9 0 1 1-18 0 9 9 0 0 1 18 0Z',
      },
    ],
  },
  {
    title: 'Seguimiento',
    items: [{ path: '/monitoreo', label: 'Monitoreo', icon: 'M3 12h4l3-8 4 16 3-8h4' }],
  },
  {
    title: 'Análisis',
    items: [{ path: '/tableros', label: 'Tableros', icon: 'M4 20V10m6 10V4m6 16v-7m4 7H2' }],
  },
  {
    title: 'Catálogo',
    items: [
      {
        path: '/fuentes',
        label: 'Fuentes',
        icon: 'M4 6c0-1.7 3.6-3 8-3s8 1.3 8 3-3.6 3-8 3-8-1.3-8-3Zm0 0v6c0 1.7 3.6 3 8 3s8-1.3 8-3V6M4 12v6c0 1.7 3.6 3 8 3s8-1.3 8-3v-6',
      },
    ],
  },
];

export const ADMIN_ITEMS: readonly NavItem[] = [
  { path: '/ejecuciones', label: 'Historial de ejecuciones', icon: 'M4 6h16M4 12h16M4 18h10' },
  {
    path: '/clientes',
    label: 'Clientes y fuentes',
    icon: 'M16 20v-2a4 4 0 0 0-4-4H7a4 4 0 0 0-4 4v2m13-9a3 3 0 1 0 0-6m5 15v-2a4 4 0 0 0-3-3.9M9.5 11a3.5 3.5 0 1 0 0-7 3.5 3.5 0 0 0 0 7Z',
  },
  {
    path: '/aplicaciones',
    label: 'Aplicaciones',
    icon: 'M4 4h7v7H4zm9 0h7v7h-7zM4 13h7v7H4zm9 0h7v7h-7z',
  },
  { path: '/integracion', label: 'Integración', icon: 'm8 8-4 4 4 4m8-8 4 4-4 4m-3-11-2 14' },
  {
    path: '/mapeo-de-tipos',
    label: 'Mapeo de tipos',
    icon: 'M7 4 3 8l4 4M3 8h18M17 12l4 4-4 4M3 16h18',
  },
];

export const USERS_ITEM: NavItem = {
  path: '/usuarios',
  label: 'Usuarios',
  icon: 'M12 12a4 4 0 1 0 0-8 4 4 0 0 0 0 8Zm-7 8a7 7 0 0 1 14 0',
};
