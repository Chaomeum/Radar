-- Canal de correo (ADR 0007).
-- email_deliveries: un correo por destinatario y corrida; el despachador lo reintenta con backoff y varias instancias no lo duplican
--   (reclamo con lease en next_attempt_at, igual que webhook_deliveries). El indice unico evita encolar dos veces el mismo correo.
-- monitoring_settings.notify_emails: destinatarios del cliente separados por ';' (validados en la API).
-- monitoring_settings.notify_client_users: tambien avisa a los usuarios Client vinculados al cliente.
CREATE TABLE radar.email_deliveries (
    id UNIQUEIDENTIFIER NOT NULL CONSTRAINT pk_email_deliveries PRIMARY KEY,
    tenant_id UNIQUEIDENTIFIER NOT NULL,
    monitoring_run_id UNIQUEIDENTIFIER NULL,
    recipient NVARCHAR(320) NOT NULL,
    subject NVARCHAR(300) NOT NULL,
    text_body NVARCHAR(MAX) NOT NULL,
    html_body NVARCHAR(MAX) NOT NULL,
    status NVARCHAR(20) NOT NULL,
    attempts INT NOT NULL CONSTRAINT df_email_deliveries_attempts DEFAULT 0,
    next_attempt_at DATETIMEOFFSET NOT NULL,
    last_error NVARCHAR(2000) NULL,
    created_at DATETIMEOFFSET NOT NULL,
    sent_at DATETIMEOFFSET NULL,
    CONSTRAINT fk_email_deliveries_tenant FOREIGN KEY (tenant_id) REFERENCES radar.tenants (id),
    CONSTRAINT fk_email_deliveries_run FOREIGN KEY (monitoring_run_id) REFERENCES radar.monitoring_runs (id)
);
GO

CREATE INDEX ix_email_deliveries_due ON radar.email_deliveries (status, next_attempt_at);
GO

CREATE UNIQUE INDEX ux_email_deliveries_run_recipient ON radar.email_deliveries (monitoring_run_id, recipient) WHERE monitoring_run_id IS NOT NULL;
GO

ALTER TABLE radar.monitoring_settings ADD notify_emails NVARCHAR(2000) NULL;
GO

ALTER TABLE radar.monitoring_settings ADD notify_client_users BIT NOT NULL CONSTRAINT df_monitoring_settings_notify_client_users DEFAULT 0;
GO
