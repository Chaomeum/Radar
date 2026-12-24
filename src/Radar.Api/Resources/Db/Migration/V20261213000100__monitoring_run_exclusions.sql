-- Proveedores del alcance que una corrida de monitoreo no reviso, con el motivo (para los tableros de Power BI).
-- Covered: otra corrida del cliente ya lo reviso dentro de la ventana de deduplicacion (covered_by_run_id es esa corrida).
-- OverLimit: quedo fuera por el maximo de proveedores por corrida (covered_by_run_id es NULL).

CREATE TABLE radar.monitoring_run_exclusions (
    id UNIQUEIDENTIFIER NOT NULL CONSTRAINT pk_monitoring_run_exclusions PRIMARY KEY,
    tenant_id UNIQUEIDENTIFIER NOT NULL,
    monitoring_run_id UNIQUEIDENTIFIER NOT NULL,
    supplier_id UNIQUEIDENTIFIER NOT NULL,
    reason NVARCHAR(20) NOT NULL,
    covered_by_run_id UNIQUEIDENTIFIER NULL,
    created_at DATETIMEOFFSET NOT NULL,
    CONSTRAINT fk_monitoring_run_exclusions_tenant FOREIGN KEY (tenant_id) REFERENCES radar.tenants (id),
    CONSTRAINT fk_monitoring_run_exclusions_run FOREIGN KEY (monitoring_run_id) REFERENCES radar.monitoring_runs (id),
    CONSTRAINT fk_monitoring_run_exclusions_supplier FOREIGN KEY (supplier_id) REFERENCES radar.suppliers (id),
    CONSTRAINT fk_monitoring_run_exclusions_covered_by FOREIGN KEY (covered_by_run_id) REFERENCES radar.monitoring_runs (id),
    CONSTRAINT uq_monitoring_run_exclusions_run_supplier UNIQUE (monitoring_run_id, supplier_id),
    CONSTRAINT ck_monitoring_run_exclusions_reason CHECK (reason IN (N'Covered', N'OverLimit')),
    CONSTRAINT ck_monitoring_run_exclusions_covered_by CHECK ((reason = N'Covered' AND covered_by_run_id IS NOT NULL) OR (reason = N'OverLimit' AND covered_by_run_id IS NULL))
);
GO

CREATE INDEX ix_monitoring_run_exclusions_run_reason ON radar.monitoring_run_exclusions (monitoring_run_id, reason);
GO

CREATE INDEX ix_monitoring_run_exclusions_supplier ON radar.monitoring_run_exclusions (supplier_id);
GO

CREATE INDEX ix_monitoring_run_exclusions_covered_by ON radar.monitoring_run_exclusions (covered_by_run_id) WHERE covered_by_run_id IS NOT NULL;
GO
