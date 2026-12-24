-- Archivo de notificaciones (ADR 0006): el estado archivado es compartido por todo el cliente, igual que read_at.
-- notifications.archived_at: cuando se archivo; NULL mientras esta en la bandeja. Archivar tambien la marca como leida.
-- El indice de no leidas excluye las archivadas; el de la bandeja ordena por fecha dentro de archivadas / no archivadas.
ALTER TABLE radar.notifications ADD archived_at DATETIMEOFFSET NULL;
GO

DROP INDEX ix_notifications_unread ON radar.notifications;
GO

CREATE INDEX ix_notifications_unread ON radar.notifications (tenant_id) WHERE read_at IS NULL AND archived_at IS NULL;
GO

CREATE INDEX ix_notifications_tenant_archived_created ON radar.notifications (tenant_id, archived_at, created_at DESC);
GO
