-- Cola con prioridad del outbox (ADR 0011, paso 2).
-- outbox_messages.priority: clase de la busqueda; 0 = interactiva (busqueda individual, y el valor de las filas anteriores), 1 = masiva (lote de proveedores y monitoreo).
-- outbox_messages.tenant_id: cliente de la busqueda, para el reparto justo entre clientes (paso 3); null en los demas mensajes y en las filas anteriores.
ALTER TABLE radar.outbox_messages ADD priority TINYINT NOT NULL CONSTRAINT df_outbox_messages_priority DEFAULT 0;
GO

ALTER TABLE radar.outbox_messages ADD tenant_id UNIQUEIDENTIFIER NULL;
GO

-- Lectura del relay por clase y antiguedad, solo sobre los mensajes pendientes.
CREATE INDEX ix_outbox_messages_dispatch ON radar.outbox_messages (priority, created_at) WHERE published_at IS NULL AND parked_at IS NULL;
GO

-- El relay cuenta las busquedas en curso de cada fuente en cada lectura (antipatron Busy Database del ADR 0011).
CREATE INDEX ix_source_searches_running ON radar.source_searches (source_id) WHERE status = N'Running';
GO
