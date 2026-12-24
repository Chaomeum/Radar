-- Registro de ventanas esperadas para los tableros de cumplimiento (ADR 0010, decision 4.2).
-- monitoring_windows: una fila por ventana vencida de una programacion. Executed = hubo corrida (monitoring_run_id); Missed = el planificador la salto. El retraso es monitoring_runs.started_at - due_at.
CREATE TABLE radar.monitoring_windows (
    id UNIQUEIDENTIFIER NOT NULL CONSTRAINT pk_monitoring_windows PRIMARY KEY,
    tenant_id UNIQUEIDENTIFIER NOT NULL,
    schedule_id UNIQUEIDENTIFIER NOT NULL,
    due_at DATETIMEOFFSET NOT NULL,
    frequency NVARCHAR(20) NOT NULL,
    status NVARCHAR(20) NOT NULL,
    monitoring_run_id UNIQUEIDENTIFIER NULL,
    created_at DATETIMEOFFSET NOT NULL,
    CONSTRAINT fk_monitoring_windows_tenant FOREIGN KEY (tenant_id) REFERENCES radar.tenants (id),
    CONSTRAINT fk_monitoring_windows_schedule FOREIGN KEY (schedule_id) REFERENCES radar.monitoring_schedules (id),
    CONSTRAINT fk_monitoring_windows_run FOREIGN KEY (monitoring_run_id) REFERENCES radar.monitoring_runs (id),
    CONSTRAINT uq_monitoring_windows_schedule_due UNIQUE (schedule_id, due_at),
    CONSTRAINT ck_monitoring_windows_status CHECK (status IN (N'Executed', N'Missed')),
    CONSTRAINT ck_monitoring_windows_run CHECK ((status = N'Executed' AND monitoring_run_id IS NOT NULL) OR (status = N'Missed' AND monitoring_run_id IS NULL))
);
GO

CREATE INDEX ix_monitoring_windows_tenant_due ON radar.monitoring_windows (tenant_id, due_at);
GO

CREATE INDEX ix_monitoring_windows_run ON radar.monitoring_windows (monitoring_run_id) WHERE monitoring_run_id IS NOT NULL;
GO
