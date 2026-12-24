-- Monitoreo periodico de la cartera de proveedores y notificaciones por cliente (tenant). Ver docs/adr/0006.
-- monitoring_settings: una fila por cliente (frecuencia, hora, zona horaria, proximo disparo). La aplicacion registrada es la que crea los screenings.
-- monitoring_runs: una corrida por ventana; la unicidad (tenant_id, window_key) evita que dos instancias la dupliquen.
-- supplier_changes: resultado de comparar el screening de cada proveedor con el anterior.
-- notifications: bandeja del portal (leidas / no leidas) por cliente.
-- webhook_deliveries.screening_request_id pasa a ser opcional: los eventos de monitoreo no pertenecen a un screening.

CREATE TABLE radar.monitoring_settings (
    tenant_id UNIQUEIDENTIFIER NOT NULL CONSTRAINT pk_monitoring_settings PRIMARY KEY,
    application_id UNIQUEIDENTIFIER NOT NULL,
    is_enabled BIT NOT NULL CONSTRAINT df_monitoring_settings_enabled DEFAULT 0,
    frequency NVARCHAR(20) NOT NULL,
    time_of_day NVARCHAR(5) NOT NULL,
    time_zone NVARCHAR(64) NOT NULL,
    day_of_week INT NOT NULL,
    day_of_month INT NOT NULL,
    notify_only_on_changes BIT NOT NULL CONSTRAINT df_monitoring_settings_only_changes DEFAULT 0,
    next_run_at DATETIMEOFFSET NULL,
    last_run_at DATETIMEOFFSET NULL,
    created_at DATETIMEOFFSET NOT NULL,
    updated_at DATETIMEOFFSET NOT NULL,
    CONSTRAINT fk_monitoring_settings_tenant FOREIGN KEY (tenant_id) REFERENCES radar.tenants (id),
    CONSTRAINT fk_monitoring_settings_application FOREIGN KEY (application_id) REFERENCES radar.applications (id),
    CONSTRAINT ck_monitoring_settings_frequency CHECK (frequency IN (N'Daily', N'Weekly', N'Biweekly', N'Monthly')),
    CONSTRAINT ck_monitoring_settings_day_of_week CHECK (day_of_week BETWEEN 0 AND 6),
    CONSTRAINT ck_monitoring_settings_day_of_month CHECK (day_of_month BETWEEN 1 AND 31)
);
GO

CREATE INDEX ix_monitoring_settings_due ON radar.monitoring_settings (next_run_at) WHERE is_enabled = 1 AND next_run_at IS NOT NULL;
GO

CREATE TABLE radar.monitoring_runs (
    id UNIQUEIDENTIFIER NOT NULL CONSTRAINT pk_monitoring_runs PRIMARY KEY,
    tenant_id UNIQUEIDENTIFIER NOT NULL,
    application_id UNIQUEIDENTIFIER NOT NULL,
    window_key NVARCHAR(40) NOT NULL,
    run_trigger NVARCHAR(20) NOT NULL,
    status NVARCHAR(20) NOT NULL,
    scheduled_for DATETIMEOFFSET NULL,
    started_at DATETIMEOFFSET NOT NULL,
    completed_at DATETIMEOFFSET NULL,
    suppliers_total INT NOT NULL CONSTRAINT df_monitoring_runs_total DEFAULT 0,
    suppliers_new_findings INT NOT NULL CONSTRAINT df_monitoring_runs_new DEFAULT 0,
    suppliers_changed INT NOT NULL CONSTRAINT df_monitoring_runs_changed DEFAULT 0,
    suppliers_unchanged INT NOT NULL CONSTRAINT df_monitoring_runs_unchanged DEFAULT 0,
    suppliers_baseline INT NOT NULL CONSTRAINT df_monitoring_runs_baseline DEFAULT 0,
    suppliers_failed INT NOT NULL CONSTRAINT df_monitoring_runs_failed DEFAULT 0,
    error_code NVARCHAR(50) NULL,
    error_message NVARCHAR(500) NULL,
    CONSTRAINT fk_monitoring_runs_tenant FOREIGN KEY (tenant_id) REFERENCES radar.tenants (id),
    CONSTRAINT fk_monitoring_runs_application FOREIGN KEY (application_id) REFERENCES radar.applications (id),
    CONSTRAINT uq_monitoring_runs_window UNIQUE (tenant_id, window_key),
    CONSTRAINT ck_monitoring_runs_trigger CHECK (run_trigger IN (N'Scheduled', N'Manual')),
    CONSTRAINT ck_monitoring_runs_status CHECK (status IN (N'Starting', N'Running', N'Completed', N'Failed'))
);
GO

CREATE INDEX ix_monitoring_runs_tenant_started ON radar.monitoring_runs (tenant_id, started_at DESC);
GO

CREATE INDEX ix_monitoring_runs_open ON radar.monitoring_runs (status, started_at) WHERE status IN (N'Starting', N'Running');
GO

CREATE TABLE radar.supplier_changes (
    id UNIQUEIDENTIFIER NOT NULL CONSTRAINT pk_supplier_changes PRIMARY KEY,
    tenant_id UNIQUEIDENTIFIER NOT NULL,
    monitoring_run_id UNIQUEIDENTIFIER NOT NULL,
    supplier_id UNIQUEIDENTIFIER NOT NULL,
    supplier_name NVARCHAR(300) NOT NULL,
    screening_id UNIQUEIDENTIFIER NULL,
    previous_screening_id UNIQUEIDENTIFIER NULL,
    change_kind NVARCHAR(20) NOT NULL,
    previous_risk_level NVARCHAR(10) NULL,
    risk_level NVARCHAR(10) NULL,
    new_count INT NOT NULL CONSTRAINT df_supplier_changes_new DEFAULT 0,
    resolved_count INT NOT NULL CONSTRAINT df_supplier_changes_resolved DEFAULT 0,
    severity_increased_count INT NOT NULL CONSTRAINT df_supplier_changes_severity DEFAULT 0,
    details NVARCHAR(MAX) NULL,
    error_code NVARCHAR(50) NULL,
    created_at DATETIMEOFFSET NOT NULL,
    CONSTRAINT fk_supplier_changes_tenant FOREIGN KEY (tenant_id) REFERENCES radar.tenants (id),
    CONSTRAINT fk_supplier_changes_run FOREIGN KEY (monitoring_run_id) REFERENCES radar.monitoring_runs (id),
    CONSTRAINT fk_supplier_changes_supplier FOREIGN KEY (supplier_id) REFERENCES radar.suppliers (id),
    CONSTRAINT fk_supplier_changes_screening FOREIGN KEY (screening_id) REFERENCES radar.screening_requests (id),
    CONSTRAINT uq_supplier_changes_run_supplier UNIQUE (monitoring_run_id, supplier_id),
    CONSTRAINT ck_supplier_changes_kind CHECK (change_kind IN (N'Pending', N'Baseline', N'NewFindings', N'Changed', N'Unchanged', N'Failed')),
    CONSTRAINT ck_supplier_changes_details CHECK (details IS NULL OR ISJSON(details) = 1)
);
GO

CREATE INDEX ix_supplier_changes_run_kind ON radar.supplier_changes (monitoring_run_id, change_kind, supplier_name);
GO

CREATE INDEX ix_supplier_changes_screening ON radar.supplier_changes (screening_id) WHERE screening_id IS NOT NULL;
GO

CREATE TABLE radar.notifications (
    id UNIQUEIDENTIFIER NOT NULL CONSTRAINT pk_notifications PRIMARY KEY,
    tenant_id UNIQUEIDENTIFIER NOT NULL,
    notification_type NVARCHAR(60) NOT NULL,
    payload NVARCHAR(MAX) NOT NULL,
    link NVARCHAR(300) NULL,
    monitoring_run_id UNIQUEIDENTIFIER NULL,
    created_at DATETIMEOFFSET NOT NULL,
    read_at DATETIMEOFFSET NULL,
    CONSTRAINT fk_notifications_tenant FOREIGN KEY (tenant_id) REFERENCES radar.tenants (id),
    CONSTRAINT fk_notifications_run FOREIGN KEY (monitoring_run_id) REFERENCES radar.monitoring_runs (id),
    CONSTRAINT ck_notifications_payload CHECK (ISJSON(payload) = 1)
);
GO

CREATE INDEX ix_notifications_tenant_created ON radar.notifications (tenant_id, created_at DESC);
GO

CREATE INDEX ix_notifications_unread ON radar.notifications (tenant_id) WHERE read_at IS NULL;
GO

ALTER TABLE radar.webhook_deliveries ALTER COLUMN screening_request_id UNIQUEIDENTIFIER NULL;
GO
