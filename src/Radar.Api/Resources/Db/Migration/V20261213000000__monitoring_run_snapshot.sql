-- Historial de programaciones para los tableros de cumplimiento (ADR 0010).
-- monitoring_runs.schedule_frequency / schedule_scope_all / schedule_scope_filter: copia de la frecuencia y el alcance de la programacion al iniciar la corrida (null = corrida manual sin programacion o anterior a este cambio).
-- monitoring_schedules.deleted_at: borrado logico; las corridas conservan schedule_id. El nombre y la programacion por defecto pueden reutilizarse tras borrar.
ALTER TABLE radar.monitoring_runs ADD schedule_frequency NVARCHAR(20) NULL;
GO

ALTER TABLE radar.monitoring_runs ADD schedule_scope_all BIT NULL;
GO

ALTER TABLE radar.monitoring_runs ADD schedule_scope_filter NVARCHAR(2000) NULL;
GO

ALTER TABLE radar.monitoring_schedules ADD deleted_at DATETIMEOFFSET NULL;
GO

ALTER TABLE radar.monitoring_schedules DROP CONSTRAINT uq_monitoring_schedules_name;
GO

CREATE UNIQUE INDEX uq_monitoring_schedules_name ON radar.monitoring_schedules (tenant_id, name) WHERE deleted_at IS NULL;
GO

DROP INDEX ux_monitoring_schedules_default ON radar.monitoring_schedules;
GO

CREATE UNIQUE INDEX ux_monitoring_schedules_default ON radar.monitoring_schedules (tenant_id) WHERE is_default = 1 AND deleted_at IS NULL;
GO

DROP INDEX ix_monitoring_schedules_due ON radar.monitoring_schedules;
GO

CREATE INDEX ix_monitoring_schedules_due ON radar.monitoring_schedules (next_run_at) WHERE is_enabled = 1 AND next_run_at IS NOT NULL AND deleted_at IS NULL;
GO
