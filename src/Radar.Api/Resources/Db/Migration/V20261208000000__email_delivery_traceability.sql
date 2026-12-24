-- Trazabilidad de los correos (B2): canal, y el adjunto Excel con solo los cambios detectados.
-- attachment_content se conserva solo mientras el correo esta pendiente; al enviarse se borra y queda el nombre como rastro.
ALTER TABLE radar.email_deliveries ADD channel NVARCHAR(20) NOT NULL CONSTRAINT df_email_deliveries_channel DEFAULT N'Email';
GO

ALTER TABLE radar.email_deliveries ADD attachment_name NVARCHAR(260) NULL;
GO

ALTER TABLE radar.email_deliveries ADD attachment_content VARBINARY(MAX) NULL;
GO

CREATE INDEX ix_email_deliveries_tenant_created ON radar.email_deliveries (tenant_id, created_at DESC);
GO
