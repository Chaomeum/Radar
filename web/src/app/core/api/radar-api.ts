import { HttpClient, HttpErrorResponse, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { type Observable, firstValueFrom } from 'rxjs';
import { environment } from '../../../environments/environment';
import type { PortalProject, PortalUser } from '../../entities/auth.models';
import type {
  AdminNotificationPage,
  AdminPage,
  ApiKeyIssued,
  ApiKeyView,
  ApplicationAdmin,
  ApplicationColor,
  CatalogApplication,
  CreateScreeningRequest,
  Dashboard,
  ExecutionPage,
  SourceCall,
  EmailTestResult,
  MonitoringRun,
  MonitoringRunPage,
  MonitoringSettings,
  MonitoringSettingsInput,
  MonitoringSchedule,
  MonitoringScheduleInput,
  MonitoringSchedulePage,
  MonitoringScope,
  MonitoringScopePreview,
  EmailDeliveryPage,
  NotificationFilter,
  NotificationPage,
  PageInfo,
  RadarNotification,
  RiskCategory,
  Screening,
  ScreeningFilters,
  ScreeningPage,
  ScreeningResults,
  ScreeningStatus,
  ScreenSuppliersResult,
  SourceAdmin,
  SourceChangePage,
  SourceEndpoint,
  SourceInfo,
  Supplier,
  SupplierChangeKind,
  SupplierChangePage,
  SupplierFilter,
  SupplierImport,
  SupplierInput,
  SupplierPage,
  SupplierStatus,
  TenantAdmin,
  TenantUnreadCount,
} from '../../entities/radar.models';

const base = environment.apiBaseUrl;

/** `If-Match` con la versión (ETag) de un recurso de administración; sin versión no hay precondición. */
function ifMatch(version?: string): Record<string, string> {
  return version ? { 'If-Match': `"${version}"` } : {};
}

@Injectable({ providedIn: 'root' })
export class RadarApi {
  private readonly http = inject(HttpClient);

  /** Como `firstValueFrom`, pero abortar la señal cancela la petición HTTP y rechaza con `AbortError`. */
  private send<T>(source: Observable<T>, signal?: AbortSignal): Promise<T> {
    if (!signal) {
      return firstValueFrom(source);
    }
    return new Promise<T>((resolve, reject) => {
      const aborted = () => new DOMException('Request aborted', 'AbortError');
      if (signal.aborted) {
        reject(aborted());
        return;
      }
      const subscription = source.subscribe({ next: resolve, error: reject });
      signal.addEventListener(
        'abort',
        () => {
          subscription.unsubscribe();
          reject(aborted());
        },
        { once: true },
      );
    });
  }

  sources(): Promise<SourceInfo[]> {
    return firstValueFrom(this.http.get<SourceInfo[]>(`${base}/sources`));
  }

  saveTenantSources(sources: string[]): Promise<SourceInfo[]> {
    return firstValueFrom(this.http.put<SourceInfo[]>(`${base}/tenant/sources`, { sources }));
  }

  riskCategories(): Promise<RiskCategory[]> {
    return firstValueFrom(this.http.get<RiskCategory[]>(`${base}/risk-categories`));
  }

  createScreening(request: CreateScreeningRequest, idempotencyKey: string): Promise<Screening> {
    return firstValueFrom(
      this.http.post<Screening>(`${base}/screenings`, request, {
        headers: { 'Idempotency-Key': idempotencyKey },
      }),
    );
  }

  screenings(
    page: number,
    size: number,
    filters: ScreeningStatus | ScreeningFilters = {},
    signal?: AbortSignal,
  ): Promise<ScreeningPage> {
    const f: ScreeningFilters = typeof filters === 'string' ? { status: filters } : filters;
    let params = new HttpParams().set('page', page).set('size', size);
    for (const [key, value] of Object.entries(f)) {
      if (typeof value === 'string' && value.trim()) {
        params = params.set(key, value.trim());
      }
    }
    return this.send(this.http.get<ScreeningPage>(`${base}/screenings`, { params }), signal);
  }

  screening(id: string): Promise<Screening> {
    return firstValueFrom(this.http.get<Screening>(`${base}/screenings/${id}`));
  }

  cancelScreening(id: string): Promise<Screening> {
    return firstValueFrom(this.http.post<Screening>(`${base}/screenings/${id}/cancel`, {}));
  }

  results(id: string): Promise<ScreeningResults> {
    return firstValueFrom(this.http.get<ScreeningResults>(`${base}/screenings/${id}/results`));
  }

  adminExecutions(
    page: number,
    size: number,
    filter: { application?: string; tenant?: string; status?: ScreeningStatus | '' },
    signal?: AbortSignal,
  ): Promise<ExecutionPage> {
    let params = new HttpParams().set('page', page).set('size', size);
    for (const [key, value] of Object.entries(filter)) {
      if (value) {
        params = params.set(key, value);
      }
    }
    return this.send(this.http.get<ExecutionPage>(`${base}/admin/executions`, { params }), signal);
  }

  adminExecutionCalls(id: string, signal?: AbortSignal): Promise<SourceCall[]> {
    return this.send(this.http.get<SourceCall[]>(`${base}/admin/executions/${id}/calls`), signal);
  }

  dashboard(): Promise<Dashboard> {
    return firstValueFrom(this.http.get<Dashboard>(`${base}/dashboard`));
  }

  myProjects(): Promise<PortalProject[]> {
    return firstValueFrom(this.http.get<PortalProject[]>(`${base}/me/projects`));
  }

  users(): Promise<PortalUser[]> {
    return firstValueFrom(this.http.get<PortalUser[]>(`${base}/admin/users`));
  }

  inviteUser(user: {
    email: string;
    displayName: string;
    role: string;
    tenants?: string[];
  }): Promise<PortalUser> {
    return firstValueFrom(this.http.post<PortalUser>(`${base}/admin/users`, user));
  }

  updateUser(
    id: string,
    changes: { displayName?: string; role?: string; isActive?: boolean; tenants?: string[] },
  ): Promise<PortalUser> {
    return firstValueFrom(this.http.patch<PortalUser>(`${base}/admin/users/${id}`, changes));
  }

  async adminTenants(): Promise<TenantAdmin[]> {
    return (await this.adminList<TenantAdmin>('tenants')).content;
  }

  async adminApplications(): Promise<ApplicationAdmin[]> {
    return (await this.adminList<ApplicationAdmin>('applications')).content;
  }

  applicationCatalog(): Promise<CatalogApplication[]> {
    return firstValueFrom(this.http.get<CatalogApplication[]>(`${base}/admin/application-catalog`));
  }

  updateSource(
    code: string,
    changes: {
      description?: string;
      cacheTtlHours?: number;
      timeoutSeconds?: number;
      isActive?: boolean;
    },
  ): Promise<SourceAdmin> {
    return firstValueFrom(this.http.patch<SourceAdmin>(`${base}/admin/sources/${code}`, changes));
  }

  sourceEndpoints(code: string): Promise<SourceEndpoint[]> {
    return firstValueFrom(this.http.get<SourceEndpoint[]>(`${base}/sources/${code}/endpoints`));
  }

  sourceEndpointChanges(code: string, page: number, size: number): Promise<SourceChangePage> {
    const params = new HttpParams().set('page', page).set('size', size);
    return firstValueFrom(
      this.http.get<SourceChangePage>(`${base}/sources/${code}/endpoints/changes`, { params }),
    );
  }

  sourceChanges(code: string, page: number, size: number): Promise<SourceChangePage> {
    const params = new HttpParams().set('page', page).set('size', size);
    return firstValueFrom(
      this.http.get<SourceChangePage>(`${base}/admin/sources/${code}/changes`, { params }),
    );
  }

  /** `version` es la de la fuente (`SourceAdmin.version`); con ella la API responde 412 si otra persona la cambió. */
  changeSourceEndpoint(
    code: string,
    key: string,
    url: string,
    version?: string,
  ): Promise<SourceEndpoint> {
    return firstValueFrom(
      this.http.put<SourceEndpoint>(
        `${base}/admin/sources/${code}/endpoints/${encodeURIComponent(key)}`,
        { url },
        { headers: ifMatch(version) },
      ),
    );
  }

  restoreSourceEndpoint(code: string, key: string, version?: string): Promise<SourceEndpoint> {
    return firstValueFrom(
      this.http.delete<SourceEndpoint>(
        `${base}/admin/sources/${code}/endpoints/${encodeURIComponent(key)}`,
        { headers: ifMatch(version) },
      ),
    );
  }

  deleteSource(code: string): Promise<void> {
    return firstValueFrom(this.http.delete<void>(`${base}/admin/sources/${code}`));
  }

  async adminSources(): Promise<SourceAdmin[]> {
    const result = await firstValueFrom(
      this.http.get<SourceAdmin[] | AdminPage<SourceAdmin>>(`${base}/admin/sources`),
    );
    return Array.isArray(result) ? result : result.content;
  }

  createTenant(code: string, name: string): Promise<TenantAdmin> {
    return firstValueFrom(this.http.post<TenantAdmin>(`${base}/admin/tenants`, { code, name }));
  }

  updateTenant(code: string, changes: { name?: string; isActive?: boolean }): Promise<TenantAdmin> {
    return firstValueFrom(this.http.patch<TenantAdmin>(`${base}/admin/tenants/${code}`, changes));
  }

  /** Sube o reemplaza el logo del cliente (PNG, JPEG o WebP de hasta 256 KB). */
  uploadTenantLogo(code: string, file: Blob, fileName = 'logo'): Promise<TenantAdmin> {
    const body = new FormData();
    body.append('file', file, fileName);
    return firstValueFrom(this.http.put<TenantAdmin>(`${base}/admin/tenants/${code}/logo`, body));
  }

  deleteTenantLogo(code: string): Promise<void> {
    return firstValueFrom(this.http.delete<void>(`${base}/admin/tenants/${code}/logo`));
  }

  /** Logo de un cliente; no lleva `X-Radar-Tenant`, así el selector muestra el de varios clientes. */
  tenantLogo(code: string): Promise<Blob> {
    return firstValueFrom(
      this.http.get(`${base}/me/tenants/${code}/logo`, { responseType: 'blob' }),
    );
  }

  createApplication(
    code: string,
    name: string,
    description?: string,
    color?: ApplicationColor | null,
  ): Promise<ApplicationAdmin> {
    return firstValueFrom(
      this.http.post<ApplicationAdmin>(`${base}/admin/applications`, {
        code,
        name,
        description,
        color,
      }),
    );
  }

  updateApplication(
    code: string,
    changes: {
      name?: string;
      description?: string;
      color?: ApplicationColor | null;
      isActive?: boolean;
    },
  ): Promise<ApplicationAdmin> {
    return firstValueFrom(
      this.http.patch<ApplicationAdmin>(`${base}/admin/applications/${code}`, changes),
    );
  }

  apiKeys(application: string): Promise<ApiKeyView[]> {
    return firstValueFrom(
      this.http.get<ApiKeyView[]>(`${base}/admin/applications/${application}/api-keys`),
    );
  }

  issueApiKey(application: string, roles: string[], expiresInDays: number): Promise<ApiKeyIssued> {
    return firstValueFrom(
      this.http.post<ApiKeyIssued>(`${base}/admin/applications/${application}/api-keys`, {
        roles,
        expiresInDays,
      }),
    );
  }

  revokeApiKey(application: string, id: string): Promise<void> {
    return firstValueFrom(
      this.http.delete<void>(`${base}/admin/applications/${application}/api-keys/${id}`),
    );
  }

  /** Fuentes que usa un cliente cuando se busca desde un proyecto. */
  replaceApplicationTenantSources(
    application: string,
    tenant: string,
    sources: string[],
  ): Promise<ApplicationAdmin> {
    return firstValueFrom(
      this.http.put<ApplicationAdmin>(
        `${base}/admin/applications/${application}/tenants/${tenant}/sources`,
        { sources },
      ),
    );
  }
  linkApplicationTenants(application: string, tenants: string[]): Promise<ApplicationAdmin> {
    return firstValueFrom(
      this.http.put<ApplicationAdmin>(`${base}/admin/applications/${application}/tenants`, {
        tenants,
      }),
    );
  }

  suppliers(
    page: number,
    size: number,
    filter: SupplierFilter,
    signal?: AbortSignal,
  ): Promise<SupplierPage> {
    let params = new HttpParams().set('page', page).set('size', size);
    if (filter.q.trim()) params = params.set('q', filter.q.trim());
    if (filter.status) params = params.set('status', filter.status);
    if (filter.hasFindings) params = params.set('hasFindings', filter.hasFindings);
    return this.send(
      this.http.get<SupplierPage>(`${base}/suppliers`, {
        params: this.inventoryParams(params, filter),
      }),
      signal,
    );
  }

  /** Excel del inventario con los mismos filtros que la lista. */
  exportSuppliers(filter: SupplierFilter): Promise<Blob> {
    let params = new HttpParams();
    if (filter.q.trim()) params = params.set('q', filter.q.trim());
    if (filter.status) params = params.set('status', filter.status);
    if (filter.hasFindings) params = params.set('hasFindings', filter.hasFindings);
    return firstValueFrom(
      this.http.get(`${base}/suppliers/export.xlsx`, {
        params: this.inventoryParams(params, filter),
        responseType: 'blob',
      }),
    );
  }

  supplierScreenings(id: string, page: number, size: number): Promise<ScreeningPage> {
    const params = new HttpParams().set('page', page).set('size', size);
    return firstValueFrom(
      this.http.get<ScreeningPage>(`${base}/suppliers/${id}/screenings`, { params }),
    );
  }

  private inventoryParams(params: HttpParams, filter: SupplierFilter): HttpParams {
    for (const key of [
      'country',
      'documentType',
      'thirdPartyType',
      'sector',
      'riskLevel',
    ] as const) {
      if (filter[key]) params = params.set(key, filter[key]);
    }
    return params;
  }

  createSupplier(input: SupplierInput): Promise<Supplier> {
    return firstValueFrom(this.http.post<Supplier>(`${base}/suppliers`, input));
  }

  updateSupplier(id: string, input: SupplierInput): Promise<Supplier> {
    return firstValueFrom(this.http.put<Supplier>(`${base}/suppliers/${id}`, input));
  }

  setSupplierStatus(id: string, status: SupplierStatus): Promise<Supplier> {
    const action = status === 'Archived' ? 'archive' : 'restore';
    return firstValueFrom(this.http.post<Supplier>(`${base}/suppliers/${id}/${action}`, {}));
  }

  importSuppliers(file: File): Promise<SupplierImport> {
    const body = new FormData();
    body.append('file', file, file.name);
    return firstValueFrom(this.http.post<SupplierImport>(`${base}/suppliers/import`, body));
  }

  screeningReport(id: string): Promise<Blob> {
    return firstValueFrom(
      this.http.get(`${base}/screenings/${id}/report.pdf`, { responseType: 'blob' }),
    );
  }

  suppliersTemplate(): Promise<Blob> {
    return firstValueFrom(this.http.get(`${base}/suppliers/template`, { responseType: 'blob' }));
  }

  screenSuppliers(
    selection: { supplierIds: string[] } | { all: true },
    idempotencyKey: string,
  ): Promise<ScreenSuppliersResult> {
    return firstValueFrom(
      this.http.post<ScreenSuppliersResult>(`${base}/suppliers/screenings`, selection, {
        headers: { 'Idempotency-Key': idempotencyKey },
      }),
    );
  }

  monitoringSettings(): Promise<MonitoringSettings> {
    return firstValueFrom(this.http.get<MonitoringSettings>(`${base}/monitoring/settings`));
  }

  saveMonitoringSettings(input: MonitoringSettingsInput): Promise<MonitoringSettings> {
    return firstValueFrom(this.http.put<MonitoringSettings>(`${base}/monitoring/settings`, input));
  }

  sendTestEmail(): Promise<EmailTestResult> {
    return firstValueFrom(this.http.post<EmailTestResult>(`${base}/monitoring/email-test`, {}));
  }

  runMonitoring(): Promise<MonitoringRun> {
    return firstValueFrom(this.http.post<MonitoringRun>(`${base}/monitoring/runs`, {}));
  }

  monitoringRun(id: string): Promise<MonitoringRun> {
    return firstValueFrom(
      this.http.get<MonitoringRun>(`${base}/monitoring/runs/${encodeURIComponent(id)}`),
    );
  }

  monitoringRuns(page: number, size: number, scheduleId?: string): Promise<MonitoringRunPage> {
    let params = new HttpParams().set('page', page).set('size', size);
    if (scheduleId) params = params.set('scheduleId', scheduleId);
    return firstValueFrom(this.http.get<MonitoringRunPage>(`${base}/monitoring/runs`, { params }));
  }

  monitoringSchedules(
    page: number,
    size: number,
    q?: string,
    signal?: AbortSignal,
  ): Promise<MonitoringSchedulePage> {
    let params = new HttpParams().set('page', page).set('size', size);
    if (q) params = params.set('q', q);
    return this.send(
      this.http.get<MonitoringSchedulePage>(`${base}/monitoring/schedules`, { params }),
      signal,
    );
  }

  createMonitoringSchedule(input: MonitoringScheduleInput): Promise<MonitoringSchedule> {
    return firstValueFrom(
      this.http.post<MonitoringSchedule>(`${base}/monitoring/schedules`, input),
    );
  }

  updateMonitoringSchedule(
    id: string,
    input: MonitoringScheduleInput,
  ): Promise<MonitoringSchedule> {
    return firstValueFrom(
      this.http.put<MonitoringSchedule>(`${base}/monitoring/schedules/${id}`, input),
    );
  }

  deleteMonitoringSchedule(id: string): Promise<void> {
    return firstValueFrom(this.http.delete<void>(`${base}/monitoring/schedules/${id}`));
  }

  runMonitoringSchedule(id: string): Promise<MonitoringRun> {
    return firstValueFrom(
      this.http.post<MonitoringRun>(`${base}/monitoring/schedules/${id}/run`, {}),
    );
  }

  previewMonitoringScope(scope: MonitoringScope): Promise<MonitoringScopePreview> {
    let params = new HttpParams().set('all', scope.all);
    const lists: [string, string[]][] = [
      ['thirdPartyTypes', scope.thirdPartyTypes],
      ['sectors', scope.sectors],
      ['countries', scope.countries],
      ['riskLevels', scope.riskLevels],
      ['personTypes', scope.personTypes],
    ];
    for (const [key, values] of lists) {
      for (const v of values ?? []) params = params.append(key, v);
    }
    return firstValueFrom(
      this.http.get<MonitoringScopePreview>(`${base}/monitoring/schedules/preview`, { params }),
    );
  }
  monitoringChanges(
    runId: string,
    page: number,
    size: number,
    kind?: SupplierChangeKind | '',
    signal?: AbortSignal,
  ): Promise<SupplierChangePage> {
    let params = new HttpParams().set('page', page).set('size', size);
    if (kind) params = params.set('kind', kind);
    return this.send(
      this.http.get<SupplierChangePage>(`${base}/monitoring/runs/${runId}/changes`, { params }),
      signal,
    );
  }

  notifications(
    page: number,
    size: number,
    filter: NotificationFilter,
    signal?: AbortSignal,
  ): Promise<NotificationPage> {
    let params = new HttpParams().set('page', page).set('size', size);
    if (filter === 'unread') params = params.set('unread', true);
    if (filter === 'archived') params = params.set('archived', true);
    return this.send(this.http.get<NotificationPage>(`${base}/notifications`, { params }), signal);
  }

  emailDeliveries(
    page: number,
    size: number,
    from: string | null,
    to: string | null,
    signal?: AbortSignal,
  ): Promise<EmailDeliveryPage> {
    let params = new HttpParams().set('page', page).set('size', size);
    // The portal filters by calendar day (UTC); the API takes instants.
    if (from) params = params.set('from', `${from}T00:00:00Z`);
    if (to)
      params = params.set('to', new Date(Date.parse(`${to}T00:00:00Z`) + 86_400_000).toISOString());
    return this.send(
      this.http.get<EmailDeliveryPage>(`${base}/notifications/deliveries`, { params }),
      signal,
    );
  }

  async unreadNotifications(): Promise<number> {
    const view = await firstValueFrom(
      this.http.get<{ count: number }>(`${base}/notifications/unread-count`),
    );
    return view.count;
  }

  /** Without `tenant` it marks within the current client; EY admins pass the item's client code. */
  markNotificationRead(id: string, tenant?: string): Promise<{ updated: number }> {
    const headers = tenant ? { 'X-Radar-Tenant': tenant } : undefined;
    return firstValueFrom(
      this.http.post<{ updated: number }>(`${base}/notifications/${id}/read`, {}, { headers }),
    );
  }

  adminNotifications(
    page: number,
    size: number,
    filter: { tenantId?: string | null; unread?: boolean },
    signal?: AbortSignal,
  ): Promise<AdminNotificationPage> {
    let params = new HttpParams().set('page', page).set('size', size);
    if (filter.tenantId) params = params.set('tenantId', filter.tenantId);
    if (filter.unread) params = params.set('unread', true);
    return this.send(
      this.http.get<AdminNotificationPage>(`${base}/admin/notifications`, { params }),
      signal,
    );
  }

  adminUnreadCounts(signal?: AbortSignal): Promise<TenantUnreadCount[]> {
    return this.send(
      this.http.get<TenantUnreadCount[]>(`${base}/admin/notifications/unread-counts`),
      signal,
    );
  }

  markAllNotificationsRead(): Promise<{ updated: number }> {
    return firstValueFrom(
      this.http.post<{ updated: number }>(`${base}/notifications/read-all`, {}),
    );
  }

  /** Archives it for the whole client team and marks it read. */
  archiveNotification(id: string): Promise<RadarNotification> {
    return firstValueFrom(
      this.http.post<RadarNotification>(`${base}/notifications/${id}/archive`, {}),
    );
  }

  /** Returns it to the inbox; its read state does not change. */
  unarchiveNotification(id: string): Promise<RadarNotification> {
    return firstValueFrom(
      this.http.post<RadarNotification>(`${base}/notifications/${id}/unarchive`, {}),
    );
  }

  evidence(id: string): Promise<Blob> {
    return firstValueFrom(
      this.http.get(`${base}/evidences/${id}/content`, { responseType: 'blob' }),
    );
  }

  private async adminList<T>(resource: string): Promise<AdminPage<T>> {
    const content: T[] = [];
    for (let page = 0; ; page++) {
      const params = new HttpParams().set('size', 100).set('page', page);
      const response = await firstValueFrom(
        this.http.get<AdminPage<T> & { page?: Partial<PageInfo> }>(`${base}/admin/${resource}`, {
          params,
        }),
      );
      content.push(...response.content);
      if (!response.page?.hasNext) {
        return { content };
      }
    }
  }
}

/** Catálogo `code` → texto; las páginas de administración añaden el suyo con `admin-error-messages.ts` al cargarse. */
export const ERROR_MESSAGES: Record<string, string> = {
  TENANT_REQUIRED: 'Elige el cliente con el que vas a trabajar.',
  TENANT_NOT_ALLOWED: 'Tu aplicación no tiene acceso a ese cliente.',
  APPLICATION_NOT_REGISTERED: 'Tu aplicación no está registrada o está inactiva en Radar.',
  NO_SOURCES_SELECTED: 'El cliente no tiene fuentes activas. Elige al menos una.',
  SOURCE_NOT_ENABLED: 'Una de las fuentes pedidas no está elegida por el cliente.',
  SOURCE_NOT_AVAILABLE: 'Una de las fuentes no existe o no está activa.',
  IDEMPOTENCY_CONFLICT: 'Ya enviaste esa Idempotency-Key con otro contenido.',
  CODE_CONFLICT: 'Ya existe un registro con ese código, o alguien lo cambió al mismo tiempo.',
  PRECONDITION_FAILED:
    'El registro cambió desde que lo abriste. Recarga la lista e inténtalo de nuevo.',
  EVIDENCE_NOT_FOUND: 'La evidencia no existe.',
  SCREENING_NOT_FOUND: 'La búsqueda no existe.',
  SOURCE_NOT_FOUND: 'La fuente no existe.',
  TENANT_NOT_FOUND: 'El cliente no existe.',
  USER_NOT_FOUND: 'El usuario no existe.',
  DELIVERY_NOT_FOUND: 'La entrega no existe.',
  SUPPLIER_NOT_FOUND: 'El proveedor no existe.',
  SUPPLIER_IMPORT_NOT_FOUND: 'La carga no existe.',
  SUPPLIER_CONFLICT:
    'El cliente ya tiene un proveedor con ese país y documento (o con ese nombre, si no tiene documento).',
  SUPPLIER_IMPORT_INVALID:
    'El archivo no es un Excel (.xlsx) válido o su encabezado no coincide con la plantilla.',
  SUPPLIER_IMPORT_TOO_LARGE:
    'El archivo es demasiado grande o tiene demasiadas filas. Divídelo en partes.',
  SUPPLIER_SCREENING_LIMIT_EXCEEDED:
    'Pediste escanear demasiados proveedores. Elige menos.',
  APPLICATION_NOT_FOUND: 'La aplicación no existe.',
  MONITORING_RUN_NOT_FOUND: 'La corrida de monitoreo no existe.',
  NOTIFICATION_NOT_FOUND: 'La notificación no existe.',
  SCREENING_NOT_COMPLETED: 'La búsqueda aún no termina; el reporte estará disponible al finalizar.',
  MONITORING_RUN_IN_PROGRESS:
    'Ya hay una revisión en curso para este cliente. Espera a que termine.',
  SCHEDULE_NOT_FOUND: 'No encontramos esa programación. Quizá ya la eliminaron.',
  SCHEDULE_NAME_TAKEN: 'Ya tienes una programación con ese nombre. Elige otro.',
  SCHEDULE_LIMIT_REACHED:
    'Llegaste al máximo de programaciones por cliente. Elimina alguna para crear otra.',
  MONITORING_RUN_TOO_SOON: 'Lanzaste otra revisión hace poco. Inténtalo de nuevo en unos minutos.',
  RATE_LIMITED:
    'Llegaste al límite de búsquedas por minuto de este cliente. Espera un momento e inténtalo de nuevo.',
};

/** Spanish text by HTTP status for the errors whose `code` the portal does not know; the API text is English. */
function statusMessage(status: number): string {
  if (status === 0) return 'No se pudo conectar con el servidor.';
  if (status === 400 || status === 422) return 'Los datos enviados no son válidos.';
  if (status === 401) return 'Tu sesión no es válida o expiró.';
  if (status === 403) return 'No tienes permiso para esta operación.';
  if (status === 404) return 'No se encontró el recurso.';
  if (status === 409) return 'La operación entra en conflicto con el estado actual.';
  if (status === 429) return 'Hay demasiadas solicitudes. Espera un momento e inténtalo de nuevo.';
  if (status >= 500) return 'El servidor no pudo completar la operación. Inténtalo más tarde.';
  return `Error ${status}.`;
}

/** Message for an error in Spanish: the stable `code` of the problem details, then the HTTP status; the English server `detail` is only appended as a technical note. */
export function errorMessage(error: unknown): string {
  if (error instanceof HttpErrorResponse) {
    const body = error.error as { code?: string; detail?: string } | null;
    const known = body?.code ? ERROR_MESSAGES[body.code] : undefined;
    if (known) return known;
    const message = statusMessage(error.status);
    return body?.detail ? `${message} Detalle: ${body.detail}` : message;
  }
  return error instanceof Error ? error.message : 'Ocurrió un error inesperado.';
}

/** Error ready to show: Spanish text, the HTTP status when there was one, and the `traceId` support needs to find it in the logs. */
export interface UiError {
  message: string;
  status: number | null;
  traceId: string | null;
}

export function uiError(error: unknown): UiError {
  if (error instanceof HttpErrorResponse) {
    const traceId = (error.error as { traceId?: unknown } | null)?.traceId;
    return {
      message: errorMessage(error),
      status: error.status,
      traceId: typeof traceId === 'string' && traceId ? traceId : null,
    };
  }
  return { message: errorMessage(error), status: null, traceId: null };
}

/** Error that does not come from the API (for example a local validation). */
export function plainError(message: string): UiError {
  return { message, status: null, traceId: null };
}

/** The request was refused for a reason a retry cannot change (4xx other than timeout and throttling). */
export function isPermanentError(error: unknown): boolean {
  return (
    error instanceof HttpErrorResponse &&
    error.status >= 400 &&
    error.status < 500 &&
    error.status !== 408 &&
    error.status !== 429
  );
}
