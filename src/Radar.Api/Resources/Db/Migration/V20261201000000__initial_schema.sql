-- Esquema inicial de Radar: una sola base para todos los clientes (tenants) y todas las fuentes.
-- Las tablas son genéricas: el detalle de cada fuente va en source_results.payload (JSON con esquema versionado)
-- y los hallazgos normalizados en findings. Agregar una fuente es una fila en sources, sin migraciones.

-- Catálogo y acceso -------------------------------------------------------------------------------------------------

CREATE TABLE radar.tenants (
    id UNIQUEIDENTIFIER NOT NULL CONSTRAINT pk_tenants PRIMARY KEY,
    code NVARCHAR(50) NOT NULL,
    name NVARCHAR(200) NOT NULL,
    is_active BIT NOT NULL CONSTRAINT df_tenants_is_active DEFAULT 1,
    created_at DATETIMEOFFSET NOT NULL,
    updated_at DATETIMEOFFSET NOT NULL,
    CONSTRAINT uq_tenants_code UNIQUE (code)
);
GO

CREATE TABLE radar.applications (
    id UNIQUEIDENTIFIER NOT NULL CONSTRAINT pk_applications PRIMARY KEY,
    code NVARCHAR(50) NOT NULL,
    name NVARCHAR(200) NOT NULL,
    entra_app_id NVARCHAR(100) NULL,
    webhook_url NVARCHAR(2000) NULL,
    webhook_secret_ref NVARCHAR(200) NULL,
    is_active BIT NOT NULL CONSTRAINT df_applications_is_active DEFAULT 1,
    created_at DATETIMEOFFSET NOT NULL,
    updated_at DATETIMEOFFSET NOT NULL,
    CONSTRAINT uq_applications_code UNIQUE (code)
);
GO

CREATE UNIQUE INDEX ux_applications_entra_app_id ON radar.applications (entra_app_id) WHERE entra_app_id IS NOT NULL;
GO

CREATE TABLE radar.application_tenants (
    application_id UNIQUEIDENTIFIER NOT NULL,
    tenant_id UNIQUEIDENTIFIER NOT NULL,
    linked_at DATETIMEOFFSET NOT NULL,
    CONSTRAINT pk_application_tenants PRIMARY KEY (application_id, tenant_id),
    CONSTRAINT fk_application_tenants_application FOREIGN KEY (application_id) REFERENCES radar.applications (id) ON DELETE CASCADE,
    CONSTRAINT fk_application_tenants_tenant FOREIGN KEY (tenant_id) REFERENCES radar.tenants (id) ON DELETE CASCADE
);
GO

CREATE INDEX ix_application_tenants_tenant ON radar.application_tenants (tenant_id);
GO

CREATE TABLE radar.sources (
    id UNIQUEIDENTIFIER NOT NULL CONSTRAINT pk_sources PRIMARY KEY,
    code NVARCHAR(20) NOT NULL,
    name NVARCHAR(200) NOT NULL,
    description NVARCHAR(1000) NOT NULL,
    country NVARCHAR(3) NOT NULL,
    category NVARCHAR(50) NOT NULL,
    execution_profile NVARCHAR(20) NOT NULL,
    subject_types NVARCHAR(100) NOT NULL,
    cache_ttl_hours INT NOT NULL,
    timeout_seconds INT NOT NULL,
    max_concurrency INT NOT NULL,
    payload_schema_version INT NOT NULL,
    settings NVARCHAR(MAX) NOT NULL CONSTRAINT df_sources_settings DEFAULT N'{}',
    is_active BIT NOT NULL CONSTRAINT df_sources_is_active DEFAULT 1,
    created_at DATETIMEOFFSET NOT NULL,
    updated_at DATETIMEOFFSET NOT NULL,
    CONSTRAINT uq_sources_code UNIQUE (code),
    CONSTRAINT ck_sources_execution_profile CHECK (execution_profile IN (N'Http', N'Browser', N'Python')),
    CONSTRAINT ck_sources_settings CHECK (ISJSON(settings) = 1),
    CONSTRAINT ck_sources_cache_ttl_hours CHECK (cache_ttl_hours BETWEEN 0 AND 8760),
    CONSTRAINT ck_sources_timeout_seconds CHECK (timeout_seconds BETWEEN 5 AND 3600),
    CONSTRAINT ck_sources_max_concurrency CHECK (max_concurrency BETWEEN 1 AND 64),
    CONSTRAINT ck_sources_payload_schema_version CHECK (payload_schema_version >= 1)
);
GO

CREATE TABLE radar.tenant_sources (
    tenant_id UNIQUEIDENTIFIER NOT NULL,
    source_id UNIQUEIDENTIFIER NOT NULL,
    selected_at DATETIMEOFFSET NOT NULL,
    CONSTRAINT pk_tenant_sources PRIMARY KEY (tenant_id, source_id),
    CONSTRAINT fk_tenant_sources_tenant FOREIGN KEY (tenant_id) REFERENCES radar.tenants (id) ON DELETE CASCADE,
    CONSTRAINT fk_tenant_sources_source FOREIGN KEY (source_id) REFERENCES radar.sources (id) ON DELETE CASCADE
);
GO

CREATE TABLE radar.risk_categories (
    id UNIQUEIDENTIFIER NOT NULL CONSTRAINT pk_risk_categories PRIMARY KEY,
    [number] INT NOT NULL,
    code NVARCHAR(50) NOT NULL,
    name NVARCHAR(200) NOT NULL,
    definition NVARCHAR(2000) NOT NULL,
    default_severity NVARCHAR(10) NOT NULL,
    CONSTRAINT uq_risk_categories_number UNIQUE ([number]),
    CONSTRAINT uq_risk_categories_code UNIQUE (code),
    CONSTRAINT ck_risk_categories_default_severity CHECK (default_severity IN (N'Low', N'Medium', N'High'))
);
GO

CREATE TABLE radar.risk_terms (
    id INT IDENTITY(1, 1) NOT NULL CONSTRAINT pk_risk_terms PRIMARY KEY,
    risk_category_id UNIQUEIDENTIFIER NOT NULL,
    [language] NVARCHAR(10) NOT NULL,
    term NVARCHAR(200) NOT NULL,
    CONSTRAINT fk_risk_terms_category FOREIGN KEY (risk_category_id) REFERENCES radar.risk_categories (id) ON DELETE CASCADE,
    CONSTRAINT uq_risk_terms UNIQUE (risk_category_id, [language], term)
);
GO

-- Búsquedas ----------------------------------------------------------------------------------------------------------

CREATE TABLE radar.subjects (
    id UNIQUEIDENTIFIER NOT NULL CONSTRAINT pk_subjects PRIMARY KEY,
    tenant_id UNIQUEIDENTIFIER NOT NULL,
    subject_type NVARCHAR(20) NOT NULL,
    country NVARCHAR(2) NULL,
    tax_id NVARCHAR(30) NULL,
    full_name NVARCHAR(300) NOT NULL,
    normalized_name NVARCHAR(300) NOT NULL,
    subject_key CHAR(64) NOT NULL,
    created_at DATETIMEOFFSET NOT NULL,
    CONSTRAINT fk_subjects_tenant FOREIGN KEY (tenant_id) REFERENCES radar.tenants (id),
    CONSTRAINT uq_subjects_key UNIQUE (tenant_id, subject_key),
    CONSTRAINT ck_subjects_subject_type CHECK (subject_type IN (N'Company', N'Person'))
);
GO

CREATE TABLE radar.screening_requests (
    id UNIQUEIDENTIFIER NOT NULL CONSTRAINT pk_screening_requests PRIMARY KEY,
    tenant_id UNIQUEIDENTIFIER NOT NULL,
    application_id UNIQUEIDENTIFIER NOT NULL,
    external_reference NVARCHAR(200) NULL,
    idempotency_key NVARCHAR(100) NULL,
    request_hash CHAR(64) NOT NULL,
    status NVARCHAR(20) NOT NULL,
    requested_at DATETIMEOFFSET NOT NULL,
    completed_at DATETIMEOFFSET NULL,
    CONSTRAINT fk_screening_requests_tenant FOREIGN KEY (tenant_id) REFERENCES radar.tenants (id),
    CONSTRAINT fk_screening_requests_application FOREIGN KEY (application_id) REFERENCES radar.applications (id),
    CONSTRAINT ck_screening_requests_status CHECK (status IN (N'Pending', N'Running', N'Completed', N'CompletedWithErrors'))
);
GO

CREATE UNIQUE INDEX ux_screening_requests_idempotency
    ON radar.screening_requests (tenant_id, application_id, idempotency_key) WHERE idempotency_key IS NOT NULL;
GO

CREATE INDEX ix_screening_requests_tenant_requested_at ON radar.screening_requests (tenant_id, requested_at DESC);
GO

CREATE INDEX ix_screening_requests_external_reference
    ON radar.screening_requests (tenant_id, external_reference) WHERE external_reference IS NOT NULL;
GO

CREATE TABLE radar.screening_subjects (
    id UNIQUEIDENTIFIER NOT NULL CONSTRAINT pk_screening_subjects PRIMARY KEY,
    tenant_id UNIQUEIDENTIFIER NOT NULL,
    screening_request_id UNIQUEIDENTIFIER NOT NULL,
    subject_id UNIQUEIDENTIFIER NOT NULL,
    role NVARCHAR(50) NOT NULL,
    ordinal INT NOT NULL,
    CONSTRAINT fk_screening_subjects_request FOREIGN KEY (screening_request_id) REFERENCES radar.screening_requests (id),
    CONSTRAINT fk_screening_subjects_subject FOREIGN KEY (subject_id) REFERENCES radar.subjects (id),
    CONSTRAINT uq_screening_subjects_ordinal UNIQUE (screening_request_id, ordinal)
);
GO

CREATE INDEX ix_screening_subjects_subject ON radar.screening_subjects (subject_id);
GO

CREATE TABLE radar.source_searches (
    id UNIQUEIDENTIFIER NOT NULL CONSTRAINT pk_source_searches PRIMARY KEY,
    tenant_id UNIQUEIDENTIFIER NOT NULL,
    screening_request_id UNIQUEIDENTIFIER NOT NULL,
    screening_subject_id UNIQUEIDENTIFIER NOT NULL,
    subject_id UNIQUEIDENTIFIER NOT NULL,
    source_id UNIQUEIDENTIFIER NOT NULL,
    source_result_id UNIQUEIDENTIFIER NULL,
    status NVARCHAR(20) NOT NULL,
    from_cache BIT NOT NULL CONSTRAINT df_source_searches_from_cache DEFAULT 0,
    attempts INT NOT NULL CONSTRAINT df_source_searches_attempts DEFAULT 0,
    duration_ms INT NULL,
    error_code NVARCHAR(50) NULL,
    error_message NVARCHAR(2000) NULL,
    created_at DATETIMEOFFSET NOT NULL,
    started_at DATETIMEOFFSET NULL,
    completed_at DATETIMEOFFSET NULL,
    CONSTRAINT fk_source_searches_request FOREIGN KEY (screening_request_id) REFERENCES radar.screening_requests (id),
    CONSTRAINT fk_source_searches_screening_subject FOREIGN KEY (screening_subject_id) REFERENCES radar.screening_subjects (id),
    CONSTRAINT fk_source_searches_subject FOREIGN KEY (subject_id) REFERENCES radar.subjects (id),
    CONSTRAINT fk_source_searches_source FOREIGN KEY (source_id) REFERENCES radar.sources (id),
    CONSTRAINT ck_source_searches_status
        CHECK (status IN (N'Pending', N'Running', N'Completed', N'Failed', N'Expired', N'Skipped'))
);
GO

CREATE INDEX ix_source_searches_request ON radar.source_searches (screening_request_id);
GO

CREATE INDEX ix_source_searches_open ON radar.source_searches (created_at) WHERE status IN (N'Pending', N'Running');
GO

-- Resultados ---------------------------------------------------------------------------------------------------------

CREATE TABLE radar.source_results (
    id UNIQUEIDENTIFIER NOT NULL CONSTRAINT pk_source_results PRIMARY KEY,
    tenant_id UNIQUEIDENTIFIER NOT NULL,
    subject_id UNIQUEIDENTIFIER NOT NULL,
    source_id UNIQUEIDENTIFIER NOT NULL,
    source_search_id UNIQUEIDENTIFIER NOT NULL,
    has_matches BIT NOT NULL,
    match_count INT NOT NULL,
    summary NVARCHAR(2000) NULL,
    payload NVARCHAR(MAX) NOT NULL,
    payload_schema_version INT NOT NULL,
    retrieved_at DATETIMEOFFSET NOT NULL,
    expires_at DATETIMEOFFSET NOT NULL,
    CONSTRAINT fk_source_results_subject FOREIGN KEY (subject_id) REFERENCES radar.subjects (id),
    CONSTRAINT fk_source_results_source FOREIGN KEY (source_id) REFERENCES radar.sources (id),
    CONSTRAINT fk_source_results_search FOREIGN KEY (source_search_id) REFERENCES radar.source_searches (id),
    CONSTRAINT ck_source_results_payload CHECK (ISJSON(payload) = 1)
);
GO

CREATE INDEX ix_source_results_cache ON radar.source_results (tenant_id, subject_id, source_id, expires_at DESC);
GO

CREATE TABLE radar.findings (
    id UNIQUEIDENTIFIER NOT NULL CONSTRAINT pk_findings PRIMARY KEY,
    tenant_id UNIQUEIDENTIFIER NOT NULL,
    source_result_id UNIQUEIDENTIFIER NOT NULL,
    source_id UNIQUEIDENTIFIER NOT NULL,
    ordinal INT NOT NULL,
    finding_type NVARCHAR(30) NOT NULL,
    risk_category NVARCHAR(50) NULL,
    severity NVARCHAR(10) NULL,
    criterion NVARCHAR(10) NULL,
    involvement NVARCHAR(20) NULL,
    classifier_version NVARCHAR(50) NULL,
    relevance DECIMAL(5, 4) NULL,
    matched_name NVARCHAR(500) NULL,
    matched_document NVARCHAR(100) NULL,
    score DECIMAL(5, 2) NULL,
    description NVARCHAR(4000) NOT NULL,
    event_date DATE NULL,
    amount DECIMAL(19, 4) NULL,
    url NVARCHAR(2000) NULL,
    CONSTRAINT fk_findings_result FOREIGN KEY (source_result_id) REFERENCES radar.source_results (id) ON DELETE CASCADE,
    CONSTRAINT fk_findings_source FOREIGN KEY (source_id) REFERENCES radar.sources (id),
    CONSTRAINT ck_findings_severity CHECK (severity IN (N'Low', N'Medium', N'High'))
);
GO

CREATE INDEX ix_findings_result ON radar.findings (source_result_id, ordinal);
GO

CREATE TABLE radar.evidences (
    id UNIQUEIDENTIFIER NOT NULL CONSTRAINT pk_evidences PRIMARY KEY,
    tenant_id UNIQUEIDENTIFIER NOT NULL,
    source_result_id UNIQUEIDENTIFIER NOT NULL,
    ordinal INT NOT NULL,
    kind NVARCHAR(20) NOT NULL,
    blob_path NVARCHAR(500) NOT NULL,
    content_hash NVARCHAR(100) NOT NULL,
    source_url NVARCHAR(2000) NULL,
    created_at DATETIMEOFFSET NOT NULL,
    CONSTRAINT fk_evidences_result FOREIGN KEY (source_result_id) REFERENCES radar.source_results (id) ON DELETE CASCADE
);
GO

CREATE INDEX ix_evidences_result ON radar.evidences (source_result_id, ordinal);
GO

-- Entrega ------------------------------------------------------------------------------------------------------------

CREATE TABLE radar.webhook_deliveries (
    id UNIQUEIDENTIFIER NOT NULL CONSTRAINT pk_webhook_deliveries PRIMARY KEY,
    tenant_id UNIQUEIDENTIFIER NOT NULL,
    application_id UNIQUEIDENTIFIER NOT NULL,
    screening_request_id UNIQUEIDENTIFIER NOT NULL,
    event_type NVARCHAR(100) NOT NULL,
    payload NVARCHAR(MAX) NOT NULL,
    status NVARCHAR(20) NOT NULL,
    attempts INT NOT NULL CONSTRAINT df_webhook_deliveries_attempts DEFAULT 0,
    next_attempt_at DATETIMEOFFSET NOT NULL,
    last_status_code INT NULL,
    last_error NVARCHAR(2000) NULL,
    created_at DATETIMEOFFSET NOT NULL,
    delivered_at DATETIMEOFFSET NULL,
    CONSTRAINT fk_webhook_deliveries_application FOREIGN KEY (application_id) REFERENCES radar.applications (id),
    CONSTRAINT fk_webhook_deliveries_request FOREIGN KEY (screening_request_id) REFERENCES radar.screening_requests (id),
    CONSTRAINT ck_webhook_deliveries_status CHECK (status IN (N'Pending', N'Delivered', N'Failed')),
    CONSTRAINT ck_webhook_deliveries_payload CHECK (ISJSON(payload) = 1)
);
GO

CREATE INDEX ix_webhook_deliveries_pending ON radar.webhook_deliveries (next_attempt_at) WHERE status = N'Pending';
GO

CREATE INDEX ix_webhook_deliveries_request ON radar.webhook_deliveries (screening_request_id);
GO

-- Outbox: los mensajes a Kafka se guardan en la misma transacción que la búsqueda y un relay los publica.
CREATE TABLE radar.outbox_messages (
    id UNIQUEIDENTIFIER NOT NULL CONSTRAINT pk_outbox_messages PRIMARY KEY,
    topic NVARCHAR(200) NOT NULL,
    message_key NVARCHAR(200) NOT NULL,
    event_type NVARCHAR(100) NOT NULL,
    payload NVARCHAR(MAX) NOT NULL,
    source_search_id UNIQUEIDENTIFIER NULL,
    trace_parent NVARCHAR(100) NULL,
    created_at DATETIMEOFFSET NOT NULL,
    published_at DATETIMEOFFSET NULL,
    attempts INT NOT NULL CONSTRAINT df_outbox_messages_attempts DEFAULT 0,
    last_error NVARCHAR(2000) NULL,
    CONSTRAINT fk_outbox_messages_search FOREIGN KEY (source_search_id) REFERENCES radar.source_searches (id)
);
GO

CREATE INDEX ix_outbox_messages_unpublished ON radar.outbox_messages (created_at) WHERE published_at IS NULL;
GO
