export const SUBJECT_TYPES = ['Company', 'Person'] as const;
export type SubjectType = (typeof SUBJECT_TYPES)[number];
export const SCREENING_STATUSES = [
  'Pending',
  'Running',
  'Completed',
  'CompletedWithErrors',
] as const;
export type ScreeningStatus = (typeof SCREENING_STATUSES)[number];
export const SEARCH_STATUSES = [
  'Pending',
  'Running',
  'Completed',
  'Failed',
  'Expired',
  'Skipped',
] as const;
export type SearchStatus = (typeof SEARCH_STATUSES)[number];
export const RISK_LEVELS = ['None', 'Low', 'Medium', 'High'] as const;
export type RiskLevel = (typeof RISK_LEVELS)[number];
export const SOURCE_CATEGORIES = [
  'Sanctions',
  'Tax',
  'Judicial',
  'Regulatory',
  'AdverseMedia',
] as const;
export type SourceCategory = (typeof SOURCE_CATEGORIES)[number];
export interface SourceRequirement {
  field: string;
  description: string;
}

export type SearchScope = 'Recommended' | 'Exhaustive' | 'Custom';

export interface SourceInfo {
  allowsForeignName?: boolean;
  taxIdChecksum?: string | null;
  code: string;
  name: string;
  description: string;
  country: string | null;
  category: SourceCategory;
  subjectTypes: SubjectType[];
  requirements: SourceRequirement[];
  executionProfile: string;
  cacheTtlHours: number;
  timeoutSeconds: number;
  updatedAt: string;
  selected: boolean;
  /** Sitio público oficial de la fuente; null si no se conoce. */
  websiteUrl?: string | null;
  /** Última consulta en vivo de esta fuente para el cliente (ISO); null si nunca se consultó. */
  lastRetrievedAt?: string | null;
  isActive?: boolean;
}

export interface RiskCategory {
  number: number;
  code: string;
  name: string;
  definition: string;
  defaultSeverity: string;
}

export interface SubjectInput {
  name: string;
  type: SubjectType;
  country: string;
  taxId?: string;
  /** Tipo del documento (RUC, DNI…); `taxId` sigue siendo solo el número. */
  documentType?: string;
}

export interface CreateScreeningRequest {
  scope?: SearchScope;
  subject: SubjectInput;
  sources?: string[];
  externalReference?: string;
  refresh?: boolean;
}

export interface TenantAdmin {
  id: string;
  code: string;
  name: string;
  isActive: boolean;
  applications: string[];
  /** Versión del logo (su ETag); `null` o ausente si el cliente no tiene logo. */
  logoVersion?: string | null;
}

/** Un cliente vinculado a un proyecto, con las fuentes que usa cuando se busca desde ese proyecto. */
export interface LinkedTenant {
  code: string;
  name: string;
  isActive: boolean;
  sources: string[];
}

export interface CatalogApplication {
  code: string;
  name: string;
  description: string | null;
}

/** Paleta curada de colores de aplicación; la API valida la clave y el portal la traduce a sus tonos. */
export type ApplicationColor = 'navy' | 'burgundy' | 'forest' | 'plum' | 'teal' | 'umber';

export interface ApplicationAdmin {
  id: string;
  code: string;
  name: string;
  description?: string | null;
  /** `null` o ausente: el portal deriva el color. */
  color?: ApplicationColor | null;
  isActive: boolean;
  tenants: LinkedTenant[];
}

export type ApiKeyRole = 'Screenings.Create' | 'Screenings.Read' | 'Sources.Select';

export type ApiKeyStatus = 'Active' | 'Expired' | 'Revoked';

/** Clave de API de una aplicación (ADR 0013); nunca incluye el secreto. */
export interface ApiKeyView {
  id: string;
  keyId: string;
  roles: string[];
  status: ApiKeyStatus;
  createdAt: string;
  createdBy: string;
  expiresAt: string;
  revokedAt: string | null;
  revokedBy: string | null;
  lastUsedAt: string | null;
}

/** Respuesta de emitir una clave: `key` es el secreto completo y solo llega aquí. */
export interface ApiKeyIssued {
  id: string;
  keyId: string;
  key: string;
  roles: string[];
  createdAt: string;
  expiresAt: string;
}

export interface SourceAdmin {
  code: string;
  name: string;
  description: string;
  country: string;
  category: SourceCategory;
  isActive: boolean;
  subjectTypes?: SubjectType[];
  executionProfile?: string;
  cacheTtlHours?: number;
  timeoutSeconds?: number;
  updatedAt?: string;
  /** Versión de la fuente (su ETag); se envía en `If-Match` al cambiar sus direcciones. */
  version?: string;
}

/** Dirección que consulta una fuente (una clave de su configuración). */
export interface SourceEndpoint {
  key: string;
  url: string;
  /** Ausente si el valor inicial no se conoce (la clave se agregó después). */
  isDefault?: boolean;
  updatedAt: string | null;
  updatedBy: string | null;
}

/** Cambio de una clave de la configuración de una fuente; secretos e identificadores llegan enmascarados. */
export interface SourceChange {
  id: string;
  sourceCode: string;
  changedAt: string;
  changedBy: string | null;
  key: string;
  oldValue: string | null;
  newValue: string | null;
  correlationId: string | null;
}

export interface SourceChangePage {
  content: SourceChange[];
  page: PageInfo;
}

export interface AdminPage<T> {
  content: T[];
}

/** Alias del `type` del sujeto que Radar traduce a `Company` / `Person` al leer una solicitud. */
export interface SubjectTypeAlias {
  id: string;
  alias: string;
  normalizedAlias: string;
  type: SubjectType;
  createdAt: string;
  updatedAt: string;
}

export interface SubjectTypeAliasInput {
  alias: string;
  type: SubjectType;
}

export interface PageInfo {
  number: number;
  size: number;
  totalElements: number;
  totalPages: number;
  first: boolean;
  last: boolean;
  hasNext: boolean;
  hasPrevious: boolean;
}

export interface ScreeningSummary {
  id: string;
  status: ScreeningStatus;
  externalReference: string | null;
  subjectName: string;
  subjectType: SubjectType;
  requestedAt: string;
  completedAt: string | null;
  requestedBy?: string | null;
  origin?: ScreeningOrigin;
  subjectDocumentType?: string | null;
  subjectTaxId?: string | null;
}

export type ScreeningOrigin = 'Manual' | 'Automatic';

/** Filtros del histórico de búsquedas (se aplican en el servidor). */
export interface ScreeningFilters {
  status?: ScreeningStatus | '';
  subjectName?: string;
  subjectType?: SubjectType | '';
  requestedBy?: string;
  requestedFrom?: string;
  requestedTo?: string;
  origin?: ScreeningOrigin | '';
}

export interface ScreeningPage {
  content: ScreeningSummary[];
  page: PageInfo;
}

export interface Execution {
  id: string;
  status: ScreeningStatus;
  applicationCode: string;
  applicationName: string;
  tenantCode: string;
  tenantName: string;
  subjectName: string | null;
  subjectType: SubjectType | null;
  country: string | null;
  externalReference: string | null;
  sources: number;
  completed: number;
  failed: number;
  skipped: number;
  fromCache: number;
  requestedAt: string;
  completedAt: string | null;
}

/** Un intento de una fuente contra su servicio externo (`GET /admin/executions/{id}/calls`). Solo host, nunca la URL. */
export interface SourceCall {
  sourceCode: string;
  attempt: number;
  outcome: 'Succeeded' | 'Failed';
  errorCode: string | null;
  retryable: boolean;
  host: string | null;
  httpStatus: number | null;
  durationMs: number;
  retryAfterSeconds: number | null;
  backoffMs: number | null;
  detail: string | null;
  /** De quién fue la falla; null en llamadas correctas o de workers que no la clasifican. */
  faultKind?: string | null;
  phase?: string | null;
  exceptionType?: string | null;
  at: string;
}

export interface ExecutionPage {
  content: Execution[];
  page: PageInfo;
}

export interface SourceSearch {
  id: string;
  source: string;
  status: SearchStatus;
  fromCache: boolean;
  attempts: number;
  durationMs: number | null;
  errorCode: string | null;
  errorMessage: string | null;
  startedAt: string | null;
  completedAt: string | null;
  executionProfile: string;
  topic: string | null;
  createdAt: string;
  expiresAt: string | null;
  diagnosis: string | null;
  steps: SearchStep[];
}

export interface SearchStep {
  name: string;
  state: 'Done' | 'Active' | 'Pending' | 'Failed' | 'Skipped';
  at: string | null;
  detail: string | null;
}

export interface ScreeningCoverage {
  selected?: number | null;
  excluded?: number | null;
  planned: number;
  fresh: number;
  cached: number;
  skipped: number;
  failed: number;
  expired: number;
  cancelled: number;
  inProgress: number;
  reconciled?: boolean | null;
}

export interface Screening {
  coverage?: ScreeningCoverage;
  scope?: SearchScope | null;
  id: string;
  status: ScreeningStatus;
  externalReference: string | null;
  tenant: string;
  application: string;
  requestedAt: string;
  completedAt: string | null;
  subject: {
    id: string;
    type: SubjectType;
    name: string;
    country: string;
    taxId: string | null;
    documentType?: string | null;
  };
  searches: SourceSearch[];
  selectedCount?: number | null;
  notApplicable?: NotApplicableSource[] | null;
}

export interface NotApplicableSource {
  source: string;
  reason: string;
}

export interface Finding {
  identityEvidence?: 'NameOnly' | 'DocumentMatch' | 'Insufficient' | null;
  id: string;
  findingType: string;
  riskCategory: string | null;
  severity: string | null;
  criterion: string | null;
  involvement: string | null;
  classifierVersion: string | null;
  relevance: number | null;
  matchedName: string | null;
  matchedDocument: string | null;
  score: number | null;
  description: string | null;
  eventDate: string | null;
  amount: number | null;
  url: string | null;
}

export interface Evidence {
  id: string;
  kind: string;
  sourceUrl: string | null;
  contentHash: string | null;
  createdAt: string;
  href: string;
}

export interface SourceResult {
  id: string;
  hasMatches: boolean;
  matchCount: number;
  summary: string | null;
  retrievedAt: string;
  expiresAt: string | null;
  /** The source answered only in part; the result is never reused (ADR 0012). */
  isPartial: boolean;
  findings: Finding[];
  evidences: Evidence[];
}

export interface SourceOutcome {
  reviewCode?: string | null;
  source: string;
  sourceName: string;
  category: SourceCategory;
  status: SearchStatus;
  fromCache: boolean;
  errorCode: string | null;
  errorMessage: string | null;
  result: SourceResult | null;
}

export interface SubjectResults {
  subjectId: string;
  role: string;
  type: SubjectType;
  name: string;
  country: string;
  taxId: string | null;
  riskLevel: RiskLevel;
  sources: SourceOutcome[];
}

export interface ScreeningResults {
  scope?: SearchScope | null;
  selectedCount?: number | null;
  notApplicable?: NotApplicableSource[] | null;
  coverage?: ScreeningCoverage;
  screeningId: string;
  status: ScreeningStatus;
  subjects: SubjectResults[];
}

export type SupplierStatus = 'Active' | 'Archived';

export interface SupplierLastResult {
  screeningId: string;
  status: ScreeningStatus;
  riskLevel: RiskLevel | null;
  screenedAt: string;
}

export interface Supplier {
  id: string;
  name: string;
  type: SubjectType;
  country: string;
  taxId: string | null;
  status: SupplierStatus;
  lastResult: SupplierLastResult | null;
  createdAt: string;
  updatedAt: string;
  tradeName?: string | null;
  documentType?: string | null;
  thirdPartyType?: string | null;
  sector?: string | null;
  matchCount?: number | null;
  reviewFrequency?: string | null;
}

export interface SupplierPage {
  content: Supplier[];
  page: PageInfo;
}

export interface SupplierInput {
  name: string;
  type: SubjectType;
  country: string;
  taxId: string | null;
  tradeName?: string | null;
  documentType?: string | null;
  thirdPartyType?: string | null;
  sector?: string | null;
}

export interface SupplierFilter {
  q: string;
  status: SupplierStatus | '';
  hasFindings: '' | 'true' | 'false';
  country?: string;
  documentType?: string;
  thirdPartyType?: string;
  sector?: string;
  riskLevel?: RiskLevel | '';
}

export interface SupplierImportError {
  row: number;
  field: string | null;
  code: string;
  message: string;
}

export interface SupplierImport {
  id: string;
  fileName: string;
  requestedBy: string;
  createdAt: string;
  totalRows: number;
  created: number;
  updated: number;
  skipped: number;
  errorCount: number;
  errors: SupplierImportError[];
}

export interface ScreenSuppliersResult {
  created: number;
  screenings: { supplierId: string; screeningId: string; replayed: boolean }[];
  failed: { supplierId: string; code: string; message: string }[];
  skipped: string[];
}

export type MonitoringFrequency = 'Daily' | 'Weekly' | 'Biweekly' | 'Monthly';
export type MonitoringRunStatus = 'Starting' | 'Running' | 'Completed' | 'Failed';
export type SupplierChangeKind =
  'Pending' | 'Baseline' | 'NewFindings' | 'Changed' | 'Unchanged' | 'Failed';

export interface MonitoringSettings {
  enabled: boolean;
  frequency: MonitoringFrequency;
  timeOfDay: string;
  timeZone: string;
  dayOfWeek: number;
  dayOfMonth: number;
  notifyOnlyOnChanges: boolean;
  notifyEmails: string[];
  notifyClientUsers: boolean;
  /** La instalación puede enviar correo (Radar:Email configurado). */
  emailEnabled: boolean;
  /**
   * Ready, NoRecipients, FileProvider, NotEnabled, UnknownProvider, MissingFromAddress, MissingApiKey o
   * MissingPortalBaseUrl.
   */
  emailStatus: string;
  /** Claves de configuración que faltan (sin valores). */
  emailMissingSettings: string[];
  nextRunAt: string | null;
  lastRunAt: string | null;
  updatedAt: string | null;
}

export type MonitoringSettingsInput = Pick<
  MonitoringSettings,
  | 'enabled'
  | 'frequency'
  | 'timeOfDay'
  | 'timeZone'
  | 'dayOfWeek'
  | 'dayOfMonth'
  | 'notifyOnlyOnChanges'
  | 'notifyEmails'
  | 'notifyClientUsers'
>;

export interface MonitoringRun {
  id: string;
  trigger: 'Scheduled' | 'Manual';
  status: MonitoringRunStatus;
  scheduledFor: string | null;
  startedAt: string;
  completedAt: string | null;
  suppliersTotal: number;
  suppliersNewFindings: number;
  suppliersChanged: number;
  suppliersUnchanged: number;
  suppliersBaseline: number;
  suppliersFailed: number;
  errorCode: string | null;
  /** Correos de la revisión: total y por estado (trazabilidad en Notificaciones). */
  emailsTotal: number;
  emailsSent: number;
  emailsPending: number;
  emailsFailed: number;
  /** Programación que originó la revisión; null si fue manual global o anterior a las programaciones. */
  scheduleId?: string | null;
  scheduleName?: string | null;
  scope?: string | null;
}

/** Resultado de POST /monitoring/email-test; issue es un código de diagnóstico y error el motivo del proveedor. */
export interface EmailTestResult {
  succeeded: boolean;
  recipient: string | null;
  issue: string | null;
  error: string | null;
}

export interface MonitoringRunPage {
  content: MonitoringRun[];
  page: PageInfo;
}

export interface SupplierChange {
  supplierId: string;
  supplierName: string;
  kind: SupplierChangeKind;
  screeningId: string | null;
  previousScreeningId: string | null;
  previousRiskLevel: RiskLevel | null;
  riskLevel: RiskLevel | null;
  newCount: number;
  resolvedCount: number;
  severityIncreasedCount: number;
  errorCode: string | null;
}

export interface SupplierChangePage {
  content: SupplierChange[];
  page: PageInfo;
}

export interface RadarNotification {
  id: string;
  type: string;
  data: Record<string, unknown>;
  link: string | null;
  createdAt: string;
  readAt: string | null;
  /** Archived for the whole client team (ADR 0006); `null` while it is in the inbox. */
  archivedAt: string | null;
}

/** `inbox` lists what is not archived; `unread` is the unread part of the inbox; `archived` only the archived ones. */
export type NotificationFilter = 'inbox' | 'unread' | 'archived';

export interface EmailDelivery {
  id: string;
  createdAt: string;
  sentAt: string | null;
  recipient: string;
  channel: string;
  status: 'Pending' | 'Sent' | 'Failed';
  subject: string;
  monitoringRunId: string | null;
  attachmentName: string | null;
  attempts: number;
}

export interface EmailDeliveryPage {
  content: EmailDelivery[];
  page: PageInfo;
}

export interface NotificationPage {
  content: RadarNotification[];
  page: PageInfo;
}

/** Notificación de cualquier cliente, para la bandeja cruzada de los administradores de EY. */
export interface AdminNotification extends RadarNotification {
  tenantId: string;
  tenantCode: string;
  tenantName: string;
}

export interface AdminNotificationPage {
  content: AdminNotification[];
  page: PageInfo;
}

export interface TenantUnreadCount {
  tenantId: string;
  tenantCode: string;
  tenantName: string;
  count: number;
}

export interface DashboardFinding {
  supplierId: string;
  name: string;
  country: string | null;
  riskLevel: RiskLevel;
  screeningId: string;
  screenedAt: string;
}

/** Resumen de inicio del cliente: proveedores, última revisión, avisos sin leer y hallazgos recientes. */
export interface Dashboard {
  suppliersActive: number;
  suppliersNotScreened: number;
  suppliersClean: number;
  suppliersLowRisk: number;
  suppliersMediumRisk: number;
  suppliersHighRisk: number;
  monitoringEnabled: boolean;
  nextRunAt: string | null;
  lastRun: MonitoringRun | null;
  unreadNotifications: number;
  recentFindings: DashboardFinding[];
}

/** Alcance de una programación: `all` o filtros combinados (todos deben cumplirse; dentro de uno basta una opción). */
export interface MonitoringScope {
  all: boolean;
  thirdPartyTypes: string[];
  sectors: string[];
  countries: string[];
  riskLevels: string[];
  personTypes: string[];
}

export interface MonitoringSchedule {
  id: string;
  name: string;
  isDefault: boolean;
  enabled: boolean;
  frequency: MonitoringFrequency;
  timeOfDay: string;
  timeZone: string;
  dayOfWeek: number;
  dayOfMonth: number;
  notifyOnlyOnChanges: boolean;
  notifyEmails: string[];
  notifyClientUsers: boolean;
  scope: MonitoringScope;
  scopeLabel: string;
  suppliersInScope: number | null;
  emailEnabled: boolean;
  emailStatus: string;
  emailMissingSettings: string[];
  nextRunAt: string | null;
  lastRunAt: string | null;
  createdAt: string;
  updatedAt: string | null;
}

export type MonitoringScheduleInput = Pick<
  MonitoringSchedule,
  | 'name'
  | 'enabled'
  | 'frequency'
  | 'timeOfDay'
  | 'timeZone'
  | 'dayOfWeek'
  | 'dayOfMonth'
  | 'notifyOnlyOnChanges'
  | 'notifyEmails'
  | 'notifyClientUsers'
  | 'scope'
>;

export interface MonitoringSchedulePage {
  content: MonitoringSchedule[];
  page: PageInfo;
}

export interface MonitoringScopePreview {
  suppliers: number;
  scopeLabel: string;
}
/** Datos mínimos del correo de una programación o de la configuración. */
export interface EmailInfo {
  notifyEmails: string[];
  notifyClientUsers: boolean;
  emailStatus: string;
  emailMissingSettings: string[];
}
