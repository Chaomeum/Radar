-- Correos a usuarios del portal (invitacion): no pertenecen a ningun cliente, asi que tenant_id pasa a admitir NULL.
-- user_id: usuario del que trata el correo. dedup_key: nombra el hecho que se avisa (por ejemplo user-invited:{id}); el indice unico evita encolarlo dos veces.
-- Solo expande: ninguna fila ni consumidor existente cambia.
ALTER TABLE radar.email_deliveries ALTER COLUMN tenant_id UNIQUEIDENTIFIER NULL;
GO

ALTER TABLE radar.email_deliveries ADD user_id UNIQUEIDENTIFIER NULL;
GO

ALTER TABLE radar.email_deliveries ADD dedup_key NVARCHAR(200) NULL;
GO

ALTER TABLE radar.email_deliveries ADD CONSTRAINT fk_email_deliveries_user FOREIGN KEY (user_id) REFERENCES radar.users (id);
GO

CREATE UNIQUE INDEX ux_email_deliveries_dedup_key ON radar.email_deliveries (dedup_key) WHERE dedup_key IS NOT NULL;
GO
