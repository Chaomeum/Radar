-- Programaciones de monitoreo multiples por cliente (ADR 0009). Cambio solo aditivo.
-- monitoring_schedules: varias filas por cliente, cada una con su frecuencia, zona horaria, destinatarios y alcance (scope_all o scope_filter JSON versionado).
-- La configuracion unica de monitoring_settings se copia como programacion "General" (is_default = 1); monitoring_settings se conserva sin cambios.
-- monitoring_runs.schedule_id / schedule_name / scope_label: de que programacion es la corrida (null = manual de toda la cartera o anterior), con el nombre y el alcance resueltos al iniciarla.
CREATE TABLE radar.monitoring_schedules (
    id UNIQUEIDENTIFIER NOT NULL CONSTRAINT pk_monitoring_schedules PRIMARY KEY,
    tenant_id UNIQUEIDENTIFIER NOT NULL,
    application_id UNIQUEIDENTIFIER NOT NULL,
    name NVARCHAR(80) NOT NULL,
    is_default BIT NOT NULL CONSTRAINT df_monitoring_schedules_default DEFAULT 0,
    is_enabled BIT NOT NULL CONSTRAINT df_monitoring_schedules_enabled DEFAULT 0,
    frequency NVARCHAR(20) NOT NULL,
    time_of_day NVARCHAR(5) NOT NULL,
    time_zone NVARCHAR(64) NOT NULL,
    day_of_week INT NOT NULL,
    day_of_month INT NOT NULL,
    notify_only_on_changes BIT NOT NULL CONSTRAINT df_monitoring_schedules_only_changes DEFAULT 0,
    notify_emails NVARCHAR(2000) NULL,
    notify_client_users BIT NOT NULL CONSTRAINT df_monitoring_schedules_client_users DEFAULT 0,
    scope_all BIT NOT NULL CONSTRAINT df_monitoring_schedules_scope_all DEFAULT 1,
    scope_filter NVARCHAR(2000) NULL,
    next_run_at DATETIMEOFFSET NULL,
    last_run_at DATETIMEOFFSET NULL,
    created_at DATETIMEOFFSET NOT NULL,
    updated_at DATETIMEOFFSET NOT NULL,
    CONSTRAINT fk_monitoring_schedules_tenant FOREIGN KEY (tenant_id) REFERENCES radar.tenants (id),
    CONSTRAINT fk_monitoring_schedules_application FOREIGN KEY (application_id) REFERENCES radar.applications (id),
    CONSTRAINT uq_monitoring_schedules_name UNIQUE (tenant_id, name),
    CONSTRAINT ck_monitoring_schedules_frequency CHECK (frequency IN (N'Daily', N'Weekly', N'Biweekly', N'Monthly')),
    CONSTRAINT ck_monitoring_schedules_day_of_week CHECK (day_of_week BETWEEN 0 AND 6),
    CONSTRAINT ck_monitoring_schedules_day_of_month CHECK (day_of_month BETWEEN 1 AND 31),
    CONSTRAINT ck_monitoring_schedules_scope CHECK (scope_filter IS NULL OR ISJSON(scope_filter) = 1)
);
GO

CREATE INDEX ix_monitoring_schedules_due ON radar.monitoring_schedules (next_run_at) WHERE is_enabled = 1 AND next_run_at IS NOT NULL;
GO

CREATE UNIQUE INDEX ux_monitoring_schedules_default ON radar.monitoring_schedules (tenant_id) WHERE is_default = 1;
GO

INSERT INTO radar.monitoring_schedules (id, tenant_id, application_id, name, is_default, is_enabled, frequency, time_of_day, time_zone, day_of_week, day_of_month, notify_only_on_changes, notify_emails, notify_client_users, scope_all, scope_filter, next_run_at, last_run_at, created_at, updated_at)
SELECT NEWID(), tenant_id, application_id, N'General', 1, is_enabled, frequency, time_of_day, time_zone, day_of_week, day_of_month, notify_only_on_changes, notify_emails, notify_client_users, 1, NULL, next_run_at, last_run_at, created_at, updated_at
FROM radar.monitoring_settings;
GO

ALTER TABLE radar.monitoring_runs ADD schedule_id UNIQUEIDENTIFIER NULL;
GO

ALTER TABLE radar.monitoring_runs ADD schedule_name NVARCHAR(80) NULL;
GO

ALTER TABLE radar.monitoring_runs ADD scope_label NVARCHAR(300) NULL;
GO

ALTER TABLE radar.monitoring_runs ADD CONSTRAINT fk_monitoring_runs_schedule FOREIGN KEY (schedule_id) REFERENCES radar.monitoring_schedules (id);
GO

CREATE INDEX ix_monitoring_runs_schedule_started ON radar.monitoring_runs (schedule_id, started_at DESC) WHERE schedule_id IS NOT NULL;
GO

UPDATE run SET schedule_id = schedule.id, schedule_name = schedule.name
FROM radar.monitoring_runs AS run
JOIN radar.monitoring_schedules AS schedule ON schedule.tenant_id = run.tenant_id AND schedule.is_default = 1
WHERE run.run_trigger = N'Scheduled';
GO
