import { Routes } from '@angular/router';
import { adminOnly, clientOnly } from './core/auth/role.guards';

export const routes: Routes = [
  { path: '', pathMatch: 'full', redirectTo: 'inicio' },
  {
    path: 'inicio',
    title: 'Inicio · Radar',
    loadComponent: () => import('./pages/dashboard/dashboard-page').then((m) => m.DashboardPage),
  },
  { path: 'busquedas/nueva', pathMatch: 'full', redirectTo: 'buscar' },
  {
    path: 'busquedas',
    title: 'Búsquedas · Radar',
    loadComponent: () => import('./pages/screenings/screenings-page').then((m) => m.ScreeningsPage),
  },
  {
    path: 'buscar',
    title: 'Nueva búsqueda · Radar',
    loadComponent: () =>
      import('./pages/new-screening/new-screening-page').then((m) => m.NewScreeningPage),
  },
  {
    path: 'busquedas/:id',
    title: 'Detalle de búsqueda · Radar',
    data: { onTenantSwitch: '/busquedas' },
    loadComponent: () =>
      import('./pages/screening-detail/screening-detail-page').then((m) => m.ScreeningDetailPage),
  },
  { path: 'proveedores', redirectTo: 'terceros', pathMatch: 'full' },
  {
    path: 'terceros',
    title: 'Terceros · Radar',
    loadComponent: () => import('./pages/suppliers/suppliers-page').then((m) => m.SuppliersPage),
  },
  {
    path: 'monitoreo',
    title: 'Monitoreo · Radar',
    loadComponent: () => import('./pages/monitoring/monitoring-page').then((m) => m.MonitoringPage),
  },
  {
    path: 'notificaciones',
    title: 'Notificaciones · Radar',
    loadComponent: () =>
      import('./pages/notifications/notifications-page').then((m) => m.NotificationsPage),
  },
  { path: 'tableros', pathMatch: 'full', redirectTo: 'tableros/terceros' },
  {
    path: 'tableros/:vista',
    title: 'Tableros · Radar',
    loadComponent: () => import('./pages/power-bi/power-bi-page').then((m) => m.PowerBiPage),
  },
  {
    path: 'fuentes',
    canMatch: [clientOnly],
    title: 'Fuentes · Radar',
    loadComponent: () =>
      import('./pages/sources/sources-readonly-page').then((m) => m.SourcesReadonlyPage),
  },
  {
    path: 'fuentes',
    title: 'Fuentes · Radar',
    loadComponent: () => import('./pages/sources/sources-page').then((m) => m.SourcesPage),
  },
  {
    path: 'ejecuciones',
    canActivate: [adminOnly],
    title: 'Historial de ejecuciones · Radar',
    loadComponent: () => import('./pages/executions/executions-page').then((m) => m.ExecutionsPage),
  },
  {
    path: 'clientes',
    canActivate: [adminOnly],
    title: 'Clientes · Radar',
    loadComponent: () => import('./pages/tenants/tenants-page').then((m) => m.TenantsPage),
  },
  {
    path: 'aplicaciones',
    canActivate: [adminOnly],
    title: 'Aplicaciones · Radar',
    loadComponent: () =>
      import('./pages/applications/applications-page').then((m) => m.ApplicationsPage),
  },
  {
    path: 'integracion',
    canActivate: [adminOnly],
    title: 'Integración · Radar',
    loadComponent: () =>
      import('./pages/integration/integration-page').then((m) => m.IntegrationPage),
  },
  {
    path: 'mapeo-de-tipos',
    canActivate: [adminOnly],
    title: 'Mapeo de tipos · Radar',
    loadComponent: () =>
      import('./pages/subject-type-aliases/subject-type-aliases-page').then(
        (m) => m.SubjectTypeAliasesPage,
      ),
  },
  {
    path: 'usuarios',
    canActivate: [adminOnly],
    title: 'Usuarios · Radar',
    loadComponent: () => import('./pages/users/users-page').then((m) => m.UsersPage),
  },
  {
    path: 'configuracion',
    title: 'Configuración · Radar',
    loadComponent: () => import('./pages/settings/settings-page').then((m) => m.SettingsPage),
  },
  {
    path: 'prohibido',
    title: 'Acceso prohibido · Radar',
    loadComponent: () => import('./pages/forbidden/forbidden-page').then((m) => m.ForbiddenPage),
  },
  { path: '**', redirectTo: 'inicio' },
];
