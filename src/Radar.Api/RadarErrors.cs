using System.Net;
using FvIntegrityAi.Chassis.Errors;

namespace Radar.Api;

/// <summary>The error codes of Radar, returned as <c>code</c> in the problem details.</summary>
public static class RadarErrors
{
    public static readonly ErrorCode TenantRequired = new("TENANT_REQUIRED", HttpStatusCode.BadRequest);
    public static readonly ErrorCode TenantNotAllowed = new("TENANT_NOT_ALLOWED", HttpStatusCode.Forbidden);
    public static readonly ErrorCode ApplicationNotRegistered = new("APPLICATION_NOT_REGISTERED", HttpStatusCode.Forbidden);
    public static readonly ErrorCode ApiKeyNotAllowed = new("API_KEY_NOT_ALLOWED", HttpStatusCode.Forbidden);
    public static readonly ErrorCode NoSourcesSelected = new("NO_SOURCES_SELECTED", HttpStatusCode.UnprocessableContent);
    public static readonly ErrorCode SourceNotEnabled = new("SOURCE_NOT_ENABLED", HttpStatusCode.UnprocessableContent);
    public static readonly ErrorCode SourceNotAvailable = new("SOURCE_NOT_AVAILABLE", HttpStatusCode.UnprocessableContent);
    public static readonly ErrorCode IdempotencyConflict = new("IDEMPOTENCY_CONFLICT", HttpStatusCode.Conflict);
    public static readonly ErrorCode ScreeningNotCompleted = new("SCREENING_NOT_COMPLETED", HttpStatusCode.Conflict);
    public static readonly ErrorCode CodeConflict = new("CODE_CONFLICT", HttpStatusCode.Conflict);
    public static readonly ErrorCode ScreeningNotFound = new("SCREENING_NOT_FOUND", HttpStatusCode.NotFound);
    public static readonly ErrorCode EvidenceNotFound = new("EVIDENCE_NOT_FOUND", HttpStatusCode.NotFound);
    public static readonly ErrorCode SourceNotFound = new("SOURCE_NOT_FOUND", HttpStatusCode.NotFound);
    public static readonly ErrorCode SourceEndpointNotFound = new("SOURCE_ENDPOINT_NOT_FOUND", HttpStatusCode.NotFound);
    public static readonly ErrorCode SourceEndpointNoDefault = new("SOURCE_ENDPOINT_NO_DEFAULT", HttpStatusCode.Conflict);
    public static readonly ErrorCode SourceInUse = new("SOURCE_IN_USE", HttpStatusCode.Conflict);
    public static readonly ErrorCode TenantNotFound = new("TENANT_NOT_FOUND", HttpStatusCode.NotFound);
    public static readonly ErrorCode UserNotFound = new("USER_NOT_FOUND", HttpStatusCode.NotFound);
    public static readonly ErrorCode DeliveryNotFound = new("DELIVERY_NOT_FOUND", HttpStatusCode.NotFound);
    public static readonly ErrorCode OutboxMessageNotFound = new("OUTBOX_MESSAGE_NOT_FOUND", HttpStatusCode.NotFound);
    public static readonly ErrorCode ApplicationNotFound = new("APPLICATION_NOT_FOUND", HttpStatusCode.NotFound);
    public static readonly ErrorCode ApiKeyRoleNotAllowed = new("API_KEY_ROLE_NOT_ALLOWED", HttpStatusCode.BadRequest);
    public static readonly ErrorCode ApiKeyLimitReached = new("API_KEY_LIMIT_REACHED", HttpStatusCode.Conflict);
    public static readonly ErrorCode ApiKeyNotFound = new("API_KEY_NOT_FOUND", HttpStatusCode.NotFound);
    public static readonly ErrorCode SupplierNotFound = new("SUPPLIER_NOT_FOUND", HttpStatusCode.NotFound);
    public static readonly ErrorCode SupplierImportNotFound = new("SUPPLIER_IMPORT_NOT_FOUND", HttpStatusCode.NotFound);
    public static readonly ErrorCode SupplierConflict = new("SUPPLIER_CONFLICT", HttpStatusCode.Conflict);
    public static readonly ErrorCode SupplierImportInvalid = new("SUPPLIER_IMPORT_INVALID", HttpStatusCode.BadRequest);
    public static readonly ErrorCode SupplierImportTooLarge = new("SUPPLIER_IMPORT_TOO_LARGE", HttpStatusCode.RequestEntityTooLarge);
    public static readonly ErrorCode SupplierScreeningLimitExceeded = new("SUPPLIER_SCREENING_LIMIT_EXCEEDED", HttpStatusCode.UnprocessableContent);
    public static readonly ErrorCode PreconditionFailed = new("PRECONDITION_FAILED", HttpStatusCode.PreconditionFailed);
    public static readonly ErrorCode MonitoringRunNotFound = new("MONITORING_RUN_NOT_FOUND", HttpStatusCode.NotFound);
    public static readonly ErrorCode MonitoringRunInProgress = new("MONITORING_RUN_IN_PROGRESS", HttpStatusCode.Conflict);
    public static readonly ErrorCode MonitoringRunTooSoon = new("MONITORING_RUN_TOO_SOON", HttpStatusCode.TooManyRequests);
    public static readonly ErrorCode RateLimited = new("RATE_LIMITED", HttpStatusCode.TooManyRequests);
    public static readonly ErrorCode ScheduleNotFound = new("SCHEDULE_NOT_FOUND", HttpStatusCode.NotFound);
    public static readonly ErrorCode ScheduleNameTaken = new("SCHEDULE_NAME_TAKEN", HttpStatusCode.Conflict);
    public static readonly ErrorCode ScheduleLimitReached = new("SCHEDULE_LIMIT_REACHED", HttpStatusCode.Conflict);
    public static readonly ErrorCode NotificationNotFound = new("NOTIFICATION_NOT_FOUND", HttpStatusCode.NotFound);
    public static readonly ErrorCode ApplicationColorInvalid = new("APPLICATION_COLOR_INVALID", HttpStatusCode.BadRequest);
    public static readonly ErrorCode TenantLogoInvalid = new("TENANT_LOGO_INVALID", HttpStatusCode.BadRequest);
    public static readonly ErrorCode TenantLogoUnsupported = new("TENANT_LOGO_UNSUPPORTED", HttpStatusCode.UnsupportedMediaType);
    public static readonly ErrorCode TenantLogoTooLarge = new("TENANT_LOGO_TOO_LARGE", HttpStatusCode.RequestEntityTooLarge);
    public static readonly ErrorCode TenantLogoNotFound = new("TENANT_LOGO_NOT_FOUND", HttpStatusCode.NotFound);
    public static readonly ErrorCode SubjectTypeAliasInvalid = new("SUBJECT_TYPE_ALIAS_INVALID", HttpStatusCode.BadRequest);
    public static readonly ErrorCode SubjectTypeAliasNotFound = new("SUBJECT_TYPE_ALIAS_NOT_FOUND", HttpStatusCode.NotFound);
    public static readonly ErrorCode SubjectTypeAliasExists = new("SUBJECT_TYPE_ALIAS_EXISTS", HttpStatusCode.Conflict);
}
